using MediaTaqqer.Core.Import;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Parsing;

namespace MediaTaqqer.Core.Quality;

/// <summary>Ein Kriterium, in dem sich zwei Dateien unterscheiden.</summary>
/// <param name="Sign">Größer 0: die erste ist besser.</param>
public sealed record QualityDifference(int Sign, string Reason);

/// <summary>
/// Vergleicht zwei Fassungen desselben Inhalts. Das erste Kriterium mit einem Unterschied entscheidet, denn eine schärfere
/// Datei ohne die gewünschte Sprache hilft niemandem.
/// </summary>
public static class QualityRanking
{
    /// <param name="language">Sprache, die der Ton enthalten soll.</param>
    /// <returns><c>null</c>, wenn sich nichts Wesentliches unterscheidet.</returns>
    public static QualityDifference? Compare(MediaDetails first, long firstBytes, MediaDetails second, long secondBytes, string language)
    {
        return Difference(HasAudio(first, language), HasAudio(second, language), $"Ton auf {LanguageCodes.GetName(language)}")
               ?? Difference(first.Resolution ?? 0, second.Resolution ?? 0, "höhere Auflösung")
               ?? Difference(GetHdrRank(first), GetHdrRank(second), "HDR")
               ?? Difference(GetChannels(first, language), GetChannels(second, language), "mehr Tonkanäle")
               ?? CompareBitrate(first, firstBytes, second, secondBytes);
    }

    private static QualityDifference? Difference(int first, int second, string reason) => first == second ? null : new QualityDifference(first.CompareTo(second), reason);

    private static int HasAudio(MediaDetails details, string language) =>
        details.Tracks.Any(t => t.Type == TrackType.Audio && !t.IsCommentary && LanguageCodes.AreSame(t.Language, language)) ? 1 : 0;

    private static int GetHdrRank(MediaDetails details) => details.Hdr == HdrFormats.None ? 0 : 1;

    private static int GetChannels(MediaDetails details, string language)
    {
        var audio = details.Tracks.Where(t => t.Type == TrackType.Audio && !t.IsCommentary).ToList();
        var wanted = audio.Where(t => LanguageCodes.AreSame(t.Language, language)).ToList();
        return (wanted.Count > 0 ? wanted : audio).Max(t => t.Channels) ?? 0;
    }

    /// <summary>Bitrate zählt nur bei deutlichem Abstand. Neuere Codecs brauchen für dasselbe Bild etwa die Hälfte.</summary>
    private static QualityDifference? CompareBitrate(MediaDetails first, long firstBytes, MediaDetails second, long secondBytes)
    {
        if (first.Duration is not { TotalSeconds: > 0 } firstDuration || second.Duration is not { TotalSeconds: > 0 } secondDuration) return null;

        var a = firstBytes / firstDuration.TotalSeconds * GetEfficiency(first.VideoCodec);
        var b = secondBytes / secondDuration.TotalSeconds * GetEfficiency(second.VideoCodec);
        return a > b * 1.3 ? new QualityDifference(1, "höhere Datenrate") : b > a * 1.3 ? new QualityDifference(-1, "höhere Datenrate") : null;
    }

    private static double GetEfficiency(string? codec) => codec switch
    {
        null => 1,
        _ when codec.Contains("HEVC", StringComparison.OrdinalIgnoreCase) || codec.Contains("VP9", StringComparison.OrdinalIgnoreCase) => 1.8,
        _ when codec.Contains("AV1", StringComparison.OrdinalIgnoreCase) => 2.2,
        _ when codec.Contains("AVC", StringComparison.OrdinalIgnoreCase) => 1,
        _ => 0.5
    };
}
