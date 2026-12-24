using System.Text.Json;
using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Library.Settings;

namespace MediaTaqqer.Library.MediaTools;

public class MkvToolService
{
    private static readonly TimeSpan InfoTimeout = TimeSpan.FromMinutes(2);

    private readonly SettingsService _settingsService;
    private readonly IProcessRunner _processRunner;
    private readonly IFileAccessPolicy _policy;

    public MkvToolService(SettingsService settingsService, IProcessRunner processRunner, IFileAccessPolicy policy)
    {
        _settingsService = settingsService;
        _processRunner = processRunner;
        _policy = policy;
    }

    /// <summary>
    /// MKVToolNix-Exitcodes: 0 = Erfolg, 1 = Warnungen (Operation wurde trotzdem ausgeführt), 2 = Fehler.
    /// </summary>
    public static bool IsSuccessExitCode(int exitCode) => exitCode is 0 or 1;

    public async Task<string> GetMkvMergePathAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();

        // Sonst sucht das Betriebssystem über die PATH-Variable
        return ToolLocator.FindInFolder(settings.MkvToolNixPath, "mkvmerge") ?? "mkvmerge";
    }

    public async Task<string> GetMkvPropEditPathAsync()
    {
        var settings = await _settingsService.GetSettingsAsync();

        // Sonst sucht das Betriebssystem über die PATH-Variable
        return ToolLocator.FindInFolder(settings.MkvToolNixPath, "mkvpropedit") ?? "mkvpropedit";
    }

    public async Task<MkvFileInfo> GetFileInfoAsync(string filePath, CancellationToken ct = default)
    {
        _policy.EnsureAllowed(filePath, FileAccessKind.Read);
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Die MKV-Datei wurde nicht gefunden.", filePath);

        var mkvmergePath = await GetMkvMergePathAsync();
        var result = await _processRunner.RunAsync(mkvmergePath, ["-J", filePath], InfoTimeout, ct);

        if (!IsSuccessExitCode(result.ExitCode))
        {
            throw new InvalidOperationException($"mkvmerge Fehler (ExitCode {result.ExitCode}): {result.ErrorText}");
        }

        return ParseMkvMergeJson(filePath, result.StdOut);
    }

    public MkvFileInfo ParseMkvMergeJson(string filePath, string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var info = new MkvFileInfo
        {
            FilePath = filePath
        };

        if (root.TryGetProperty("container", out var container) &&
            container.TryGetProperty("properties", out var containerProps))
        {
            if (containerProps.TryGetProperty("title", out var titleProp))
            {
                info.Title = titleProp.GetString();
            }

            if (containerProps.TryGetProperty("duration", out var durProp) && durProp.TryGetInt64(out var durNs))
            {
                info.Duration = TimeSpan.FromTicks(durNs / 100);
            }
        }

        if (root.TryGetProperty("tracks", out var tracksArr))
        {
            foreach (var trackElem in tracksArr.EnumerateArray())
            {
                var track = new MkvTrack();

                if (trackElem.TryGetProperty("id", out var idProp))
                    track.Id = idProp.GetInt32();

                if (trackElem.TryGetProperty("type", out var typeProp))
                {
                    var typeStr = typeProp.GetString()?.ToLowerInvariant();
                    track.Type = typeStr switch
                    {
                        "video" => TrackType.Video,
                        "audio" => TrackType.Audio,
                        "subtitles" => TrackType.Subtitles,
                        _ => TrackType.Video
                    };
                }

                if (trackElem.TryGetProperty("codec", out var codecProp))
                {
                    track.Codec = codecProp.GetString() ?? string.Empty;
                    track.CodecFriendly = MapFriendlyCodec(track.Codec, track.Type);
                }

                if (trackElem.TryGetProperty("properties", out var props))
                {
                    if (props.TryGetProperty("language", out var langProp))
                        track.Language = langProp.GetString() ?? "und";

                    if (props.TryGetProperty("language_ietf", out var ietfProp))
                        track.LanguageIetf = ietfProp.GetString();

                    if (props.TryGetProperty("track_name", out var nameProp))
                        track.Name = nameProp.GetString();

                    if (props.TryGetProperty("default_track", out var defProp))
                        track.IsDefault = defProp.GetBoolean();

                    if (props.TryGetProperty("forced_track", out var forcedProp))
                        track.IsForced = forcedProp.GetBoolean();

                    if (props.TryGetProperty("flag_hearing_impaired", out var sdhProp))
                        track.IsHearingImpaired = sdhProp.GetBoolean();

                    if (props.TryGetProperty("flag_commentary", out var commProp))
                        track.IsCommentary = commProp.GetBoolean();

                    if (props.TryGetProperty("uid", out var uidProp) && uidProp.TryGetUInt64(out var uid))
                        track.Uid = uid;

                    // Detail-Infos zusammenstellen
                    var details = new List<string>();
                    if (props.TryGetProperty("pixel_dimensions", out var pxProp))
                    {
                        var size = pxProp.GetString() ?? "";
                        details.Add(size);
                        if (size.Split('x') is [var width, var height] && int.TryParse(width, out var w) && int.TryParse(height, out var h))
                        {
                            (track.Width, track.Height) = (w, h);
                        }
                    }

                    if (props.TryGetProperty("color_transfer_characteristics", out var transferProp) && transferProp.TryGetInt32(out var transfer))
                        track.TransferCharacteristics = transfer;
                    if (props.TryGetProperty("audio_channels", out var chProp))
                    {
                        track.Channels = chProp.GetInt32();
                        details.Add($"{track.Channels} Kanäle");
                    }

                    if (props.TryGetProperty("audio_sampling_frequency", out var freqProp))
                        details.Add($"{freqProp.GetInt32()} Hz");

                    track.Properties = string.Join(", ", details.Where(d => !string.IsNullOrEmpty(d)));
                }

                info.Tracks.Add(track);
            }
        }

        return info;
    }

    /// <summary>Schreibt die Datei nach Plan neu. Kapitel, Anhänge und Titel bleiben erhalten.</summary>
    /// <exception cref="InvalidOperationException">mkvmerge meldet einen Fehler. Eine angefangene Ausgabedatei kann übrig bleiben.</exception>
    public async Task RemuxAsync(RemuxPlan plan, string outputPath, CancellationToken ct = default)
    {
        _policy.EnsureAllowed(plan.FilePath, FileAccessKind.Read);
        _policy.EnsureAllowed(outputPath, FileAccessKind.Write);
        foreach (var subtitle in plan.Embed) _policy.EnsureAllowed(subtitle.Path, FileAccessKind.Read);

        // Große Dateien auf Netzlaufwerken dauern, abbrechen kann nur ein Mensch
        var arguments = await Task.Run(() => BuildRemuxArguments(plan, outputPath), ct);
        var result = await _processRunner.RunAsync(await GetMkvMergePathAsync(), arguments, Timeout.InfiniteTimeSpan, ct);
        if (!IsSuccessExitCode(result.ExitCode)) throw new InvalidOperationException($"mkvmerge Fehler (ExitCode {result.ExitCode}): {result.ErrorText}");
    }

    internal static List<string> BuildRemuxArguments(RemuxPlan plan, string outputPath)
    {
        var order = plan.Keep.Select(t => $"0:{t.Id}").Concat(plan.Embed.Select((_, i) => $"{i + 1}:0"));
        List<string> arguments = ["--output", outputPath, "--track-order", string.Join(',', order)];
        AddSelection(TrackType.Audio, "--audio-tracks", "--no-audio");
        AddSelection(TrackType.Subtitles, "--subtitle-tracks", "--no-subtitles");
        if (plan.NewDefaultAudioId is { } audio) arguments.AddRange(["--default-track-flag", $"{audio}:1"]);
        arguments.Add(plan.FilePath);

        foreach (var subtitle in plan.Embed)
        {
            // Ob ein Untertitel Standard sein soll, entscheidet das Profil. mkvmerge setzt den Haken sonst von sich aus
            arguments.AddRange(["--language", $"0:{subtitle.Language}", "--default-track-flag", "0:0"]);
            if (subtitle.IsForced) arguments.AddRange(["--forced-display-flag", "0:1"]);
            if (subtitle.IsHearingImpaired) arguments.AddRange(["--hearing-impaired-flag", "0:1"]);
            if (IsLegacyText(subtitle.Path)) arguments.AddRange(["--sub-charset", "0:WINDOWS-1252"]);
            arguments.Add(subtitle.Path);
        }

        return arguments;

        void AddSelection(TrackType type, string option, string none)
        {
            if (plan.Removed.All(t => t.Type != type)) return;

            var ids = plan.Keep.Where(t => t.Type == type).Select(t => t.Id).ToList();
            if (ids.Count == 0) arguments.Add(none);
            else arguments.AddRange([option, string.Join(',', ids)]);
        }
    }

    /// <summary>Alte Untertitel stehen oft nicht in UTF-8, ihre Umlaute gingen sonst verloren.</summary>
    private static bool IsLegacyText(string path)
    {
        if (Path.GetExtension(path).Equals(".sup", StringComparison.OrdinalIgnoreCase) || new FileInfo(path).Length > 10 * 1024 * 1024) return false;

        var bytes = File.ReadAllBytes(path);
        if (bytes is [0xFF, 0xFE, ..] or [0xFE, 0xFF, ..]) return false; // UTF-16, das erkennt mkvmerge selbst
        return !System.Text.Unicode.Utf8.IsValid(bytes);
    }

    /// <param name="journal">Erhält die bisherigen Werte, damit sich die Änderung zurücknehmen lässt.</param>
    public async Task ApplyBatchEditsAsync(
        string filePath,
        IEnumerable<TrackEdit> edits,
        CancellationToken ct = default,
        IChangeJournal? journal = null)
    {
        var editList = edits.ToList();
        if (!editList.Any()) return;
        _policy.EnsureAllowed(filePath, FileAccessKind.Write);

        if (journal == null)
        {
            await RunPropEditAsync(filePath, editList, ct);
            return;
        }

        var (oldEdits, newEdits) = GetEffectiveEdits(await GetFileInfoAsync(filePath, ct), editList);
        if (newEdits.Count == 0) return;

        var changeId = journal.Begin(new FileChange(
            ChangeKind.MkvTracks, filePath, filePath, JsonSerializer.Serialize(oldEdits), JsonSerializer.Serialize(newEdits)));
        try
        {
            await RunPropEditAsync(filePath, newEdits, ct);
        }
        catch
        {
            journal.Discard(changeId);
            throw;
        }

        journal.Complete(changeId);
    }

    /// <summary>Lässt Änderungen weg, die nichts ändern, und stellt den übrigen die bisherigen Werte gegenüber.</summary>
    internal static (List<TrackEdit> OldEdits, List<TrackEdit> NewEdits) GetEffectiveEdits(MkvFileInfo info, IEnumerable<TrackEdit> edits)
    {
        var oldEdits = new List<TrackEdit>();
        var newEdits = new List<TrackEdit>();
        foreach (var edit in edits)
        {
            var track = info.Tracks.Find(t => edit.TrackUid.HasValue ? t.Uid == edit.TrackUid : t.Id == edit.TrackId)
                        ?? throw new InvalidOperationException($"Spur {edit.TrackId} gibt es in der Datei nicht mehr. Bitte neu einlesen.");
            if (edit.Property == "language" && edit.Value == track.Language) continue;

            var oldValue = GetCurrentValue(track, edit.Property);
            if (oldValue == edit.Value) continue;

            oldEdits.Add(new TrackEdit { TrackId = edit.TrackId, TrackUid = edit.TrackUid, Property = edit.Property, Value = oldValue });
            newEdits.Add(edit);
        }

        return (oldEdits, newEdits);
    }

    private static string? GetCurrentValue(MkvTrack track, string property) => property switch
    {
        // Die genauere Angabe (z. B. de-AT) setzt beim Zurückschreiben auch die einfache
        "language" => track.LanguageIetf ?? track.Language,
        "name" => string.IsNullOrEmpty(track.Name) ? null : track.Name,
        "flag-default" => track.IsDefault ? "1" : "0",
        "flag-forced" => track.IsForced ? "1" : "0",
        "flag-hearing-impaired" => track.IsHearingImpaired ? "1" : "0",
        "flag-commentary" => track.IsCommentary ? "1" : "0",
        _ => throw new ArgumentOutOfRangeException(nameof(property), property, "Unbekannte Spureigenschaft.")
    };

    private async Task RunPropEditAsync(string filePath, List<TrackEdit> editList, CancellationToken ct)
    {
        var mkvpropeditPath = await GetMkvPropEditPathAsync();
        var arguments = BuildPropEditArguments(filePath, editList);

        var result = await _processRunner.RunAsync(mkvpropeditPath, arguments, ct: ct);
        if (!IsSuccessExitCode(result.ExitCode))
        {
            throw new InvalidOperationException($"mkvpropedit Fehler (ExitCode {result.ExitCode}): {result.ErrorText}");
        }
    }

    /// <summary>
    /// Zeigt den Aufruf zur Kontrolle an (nur Anzeige - ausgeführt wird immer mit <see cref="BuildPropEditArguments"/>).
    /// </summary>
    public string GenerateCommandPreview(string filePath, IEnumerable<TrackEdit> edits)
    {
        var args = BuildPropEditArguments(filePath, edits.ToList());
        return $"mkvpropedit {string.Join(' ', args.Select(QuoteForDisplay))}";
    }

    /// <summary>
    /// Baut die mkvpropedit-Argumente als einzelne Elemente (für <c>ProcessStartInfo.ArgumentList</c>).
    /// Werte wie Track-Namen mit Anführungszeichen bleiben dadurch ein einziges, unverändertes Argument.
    /// </summary>
    public List<string> BuildPropEditArguments(string filePath, List<TrackEdit> edits)
    {
        var args = new List<string> { filePath };

        // Gruppiere Edits nach Track (entweder nach UID oder nach TrackId)
        var grouped = edits.GroupBy(e => (e.TrackUid, e.TrackId));

        foreach (var group in grouped)
        {
            var (trackUid, trackId) = group.Key;
            // "=" steht für die UID; "@" wäre die Spurnummer
            var selector = trackUid.HasValue ? $"track:={trackUid.Value}" : $"track:{trackId + 1}";
            args.Add("--edit");
            args.Add(selector);

            foreach (var edit in group)
            {
                args.Add(edit.Value == null ? "--delete" : "--set");
                args.Add(edit.Value == null ? edit.Property : $"{edit.Property}={edit.Value}");
            }
        }

        return args;
    }

    private static string QuoteForDisplay(string argument)
    {
        if (argument.Length > 0 && argument.All(c => !char.IsWhiteSpace(c) && c != '"'))
            return argument;

        return $"\"{argument.Replace("\"", "\\\"")}\"";
    }

    public static string MapFriendlyCodec(string rawCodec, TrackType type)
    {
        var upper = rawCodec.ToUpperInvariant();
        if (upper.Contains("HEVC") || upper.Contains("H.265")) return "H.265 / HEVC";
        if (upper.Contains("AVC") || upper.Contains("H.264")) return "H.264 / AVC";
        if (upper.Contains("AV1")) return "AV1";
        if (upper.Contains("VP9")) return "VP9";
        if (upper.Contains("AAC")) return "AAC";
        // E-AC-3 MUSS vor AC-3 geprüft werden: 'E-AC-3' enthält 'AC-3' (und 'EAC3' enthält 'AC3')
        if (upper.Contains("E-AC-3") || upper.Contains("EAC3")) return "E-AC3 / DD+";
        if (upper.Contains("AC-3") || upper.Contains("AC3")) return "AC3 / Dolby Digital";
        if (upper.Contains("DTS-HD")) return "DTS-HD";
        if (upper.Contains("DTS")) return "DTS";
        if (upper.Contains("TRUEHD")) return "Dolby TrueHD";
        if (upper.Contains("FLAC")) return "FLAC";
        if (upper.Contains("SUBRIP") || upper.Contains("SRT") || upper.Contains("UTF8")) return "SRT";
        if (upper.Contains("VOBSUB")) return "VobSub";
        if (upper.Contains("HDMV_PGS") || upper.Contains("PGS")) return "PGS";
        if (upper.Contains("ASS") || upper.Contains("SSA")) return "ASS / SSA";

        return rawCodec;
    }
}

