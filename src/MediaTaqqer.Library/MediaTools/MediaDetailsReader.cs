using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace MediaTaqqer.Library.MediaTools;

/// <summary>
/// Liest Laufzeit und Spuren. mkvmerge kennt die Spuren aller üblichen Formate, die Laufzeit aber nur bei Matroska; bei MP4
/// und AVI ergänzt sie TagLib. ffprobe ist dafür nicht nötig.
/// </summary>
public class MediaDetailsReader(MkvToolService mkvTools, IFileAccessPolicy policy, ILogger<MediaDetailsReader>? logger = null)
{
    private const int Hdr10Transfer = 16;
    private const int HlgTransfer = 18;

    private readonly ILogger _logger = logger ?? NullLogger<MediaDetailsReader>.Instance;

    /// <returns><c>null</c>, wenn die Datei nicht lesbar ist.</returns>
    /// <exception cref="ExternalToolException">mkvmerge fehlt oder antwortet nicht.</exception>
    public virtual async Task<MediaDetails?> ReadAsync(string filePath, CancellationToken ct = default)
    {
        MkvFileInfo info;
        try
        {
            info = await mkvTools.GetFileInfoAsync(filePath, ct);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            _logger.LogWarning(ex, "{File} ist nicht lesbar", Path.GetFileName(filePath));
            return null;
        }

        if (info.Tracks.Count == 0) return null;

        var video = info.Tracks.Find(t => t.Type == TrackType.Video);
        return new MediaDetails
        {
            Duration = info.Duration > TimeSpan.Zero ? info.Duration : await Task.Run(() => ReadDuration(filePath), ct),
            Width = video?.Width,
            Height = video?.Height,
            VideoCodec = video?.CodecFriendly,
            Hdr = video?.TransferCharacteristics switch
            {
                Hdr10Transfer => HdrFormats.Hdr10,
                HlgTransfer => HdrFormats.Hlg,
                _ => HdrFormats.None
            },
            Tracks = info.Tracks,
            AudioTrackCount = info.Tracks.Count(t => t.Type == TrackType.Audio)
        };
    }

    private TimeSpan? ReadDuration(string filePath)
    {
        policy.EnsureAllowed(filePath, FileAccessKind.Read);
        try
        {
            using var file = TagLib.File.Create(filePath, TagLib.ReadStyle.Average);
            return file.Properties?.Duration is { } duration && duration > TimeSpan.Zero ? duration : null;
        }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException or UnauthorizedAccessException
                                       or ArgumentException or OverflowException or IndexOutOfRangeException or NullReferenceException)
        {
            // TagLib stolpert über manche beschädigte Datei. Ohne Laufzeit entfällt nur die Laufzeitprüfung
            _logger.LogDebug(ex, "Laufzeit von {File} nicht lesbar", Path.GetFileName(filePath));
            return null;
        }
    }
}
