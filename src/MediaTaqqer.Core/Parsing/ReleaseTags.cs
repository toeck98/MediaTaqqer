using System.Text.RegularExpressions;
using MediaTaqqer.Core.Media;

namespace MediaTaqqer.Core.Parsing;

/// <summary>
/// Technische Angaben in Namen. „Fest“ sind Angaben, die in keinem Titel vorkommen (1080p, x264). „Weich“ sind Wörter, die auch
/// zu einem Titel gehören können (German, Extended, Web); sie zählen nur im hinteren Teil des Namens.
/// </summary>
internal static partial class ReleaseTags
{
    // Alle Muster laufen auf Text, in dem Punkte und Unterstriche schon Leerzeichen sind
    private const string Start = @"(?<![\p{L}\p{N}])(?:";
    private const string End = @")(?![\p{L}\p{N}])";
    private const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture;

    private const string ResolutionWords = @"(?<lines>4320|2160|1440|1080|720|576|540|480|360)[pi](50|60)?|(?<width>3840|1920|1280|1024|854|720|640) ?x ?(?<height>\d{3,4})";
    private const string Bluray = @"u?hd[ -]?blu-?ray|blu-?ray|bd-?rip|br-?rip|bdmv|bd(25|50|66|100)|bd(?= ?(720|1080|2160)p)|(complete )?m2ts";
    private const string DvdWords = @"dvd-?rip|dvd-?r|dvd(5|9)|dvd-?scr|(pal|ntsc) dvd|dvd";
    private const string TvWords = @"hdtv(-?rip)?|uhdtv|pdtv|dsr|sat-?rip|dvb(-?rip)?|tv-?rip|webtv|hdtvrip";
    private const string CamWords = @"cam-?rip|hd-?cam|hd-?ts|telesync|telecine|hd-?tc|workprint";
    private const string VideoCodecs = @"[xh][ -]?26[456]|hevc|avc|av1|vc-?1|mpeg-?[24]|xvid|divx|vp9|10-?bit|8-?bit|hi10p?";
    private const string AudioCodecs = @"e-?ac-?3d?|ac-?3d?|ddp?[ +]?[2567] ?[01]|dd(p|\+)|dts(-?(hd|x|es|ma))*( ma)?|truehd|atmos|aac(d|(lc)?[ ]?[2567] ?[01])?|flac(d|[ ]?[2567] ?[01])?|opus|mp3|l?pcm|[2567] [01]ch";
    private const string HdrWords = @"(?<dv>dolby ?vision|do?vi|dv(?= ?hdr| ?hevc| ?2160p| ?h ?265))|(?<plus>hdr ?10 ?(\+|plus|p(?![a-z])))|(?<ten>hdr ?10|hdr)|(?<hlg>hlg)";

    /// <summary>Kürzel der Streamingdienste: nur in der Form „NF WEB“, sonst zu kurz und mehrdeutig.</summary>
    private const string WebWords = @"((nf|amzn|dsnp|hmax|max|atvp|pcok|cr|hulu|stan|itunes|it|sky|wow|rtl|joyn|ard|zdf|pmtp) )?web([ -]?(?<dl>dl(?!mux)(-?rip)?|hd)|(?<rip>-?rip)|(?= ?(x|h) ?26[45]| ?hevc| ?av1))";

    private const string FixedWords =
        ResolutionWords + "|" + Bluray + "|" + TvWords + "|" + DvdWords + "|" + CamWords + "|" + VideoCodecs + "|" + AudioCodecs + "|" + HdrWords + "|" + WebWords + "|(bd-?|dvd-?|uhd-?)?remux|2160|uhd";

    private const string GermanWords = @"german|deutsch|ger|deu|gerdub|germandub";
    private const string OtherLanguages = @"english|englisch|eng|french|vff|truefrench|italian|ita|spanish|spanisch|castellano|esp|japanese|japanisch|jap|jpn|korean|kor|chinese|mandarin|russian|rus|polish|dutch|turkish|swedish|danish|norwegian|finnish|portuguese|hindi|czech|hungarian";
    private const string LanguageWords = GermanWords + "|" + OtherLanguages;
    private const string DualWords = @"dl|ml|dual([ -]?(audio|lang(uage)?))?|multi([ -]?(lang|audio|\d))?";
    private const string SubWords = @"(ger|eng|multi|german|english|deutsch)?[ -]?subs?(bed|titles?)?|(ger|eng|de|en)sub(bed)?|omu|untertitel|forced|vostfr";
    private const string EditionWords =
        @"(?<directors>director'?s?( |-)?cut|dc|regiefassung)|(?<extended>extended([ -](cut|edition|version|collector'?s edition))?|langfassung|verlängerte fassung)|(?<uncut>uncut|ungeschnitten|ungekürzt)|(?<unrated>unrated)|(?<theatrical>theatrical([ -](cut|edition|version))?|kinofassung)|(?<final>final cut)|(?<ultimate>ultimate (cut|edition))|(?<special>special edition)|(?<remastered>(4k |digitally )?remastered|4k restored)|(?<imax>imax([ -](edition|enhanced))?)|(?<anniversary>(\d{2}(th|st|nd|rd)? )?anniversary edition)|(?<criterion>criterion([ -]collection)?)";
    private const string RevisedWords = @"proper|re-?pack|rerip|real|v[2-9]";
    private const string OtherWords =
        @"dubbed|synced|dub|line ?dubbed|ld|md|mic ?dubbed|internal|int|limited|complete|komplett|hybrid|readnfo|read nfo|nfofix|dirfix|3d|h-?sbs|h-?ou|sdr|web|uhd|4k|hdrip|hq|hd|fullhd|fhd|sd|pal|ntsc|retail|subpack|open matte|fs|ws|widescreen|doku|bonus|x|mkv|mp4|avi|nf|amzn|dsnp|hmax|atvp|pcok|hulu|dts|vostfr|untouched|full|disc|bluray";

    [GeneratedRegex(Start + FixedWords + End, Options)]
    public static partial Regex Fixed();

    [GeneratedRegex(Start + LanguageWords + "|" + DualWords + "|" + SubWords + "|" + EditionWords + "|" + RevisedWords + "|" + OtherWords + End, Options)]
    public static partial Regex Soft();

    /// <summary>Ein weiches Wort direkt am Ende des Textes.</summary>
    [GeneratedRegex(@"[ \-\[\(\{,+&]+(?:" + LanguageWords + "|" + DualWords + "|" + SubWords + "|" + EditionWords + "|" + RevisedWords + "|" + OtherWords + @")[ \-\]\)\}\[\(\{,+&]*$", Options)]
    public static partial Regex SoftAtEnd();

    [GeneratedRegex(Start + ResolutionWords + End, Options)]
    private static partial Regex Resolution();

    [GeneratedRegex(Start + @"4k|uhd" + End, Options)]
    private static partial Regex UltraHd();

    [GeneratedRegex(Start + @"(bd-?|dvd-?|uhd-?)?remux" + End, Options)]
    private static partial Regex Remux();

    [GeneratedRegex(Start + Bluray + End, Options)]
    private static partial Regex BluRay();

    [GeneratedRegex(Start + WebWords + "|web" + End, Options)]
    private static partial Regex Web();

    [GeneratedRegex(Start + TvWords + End, Options)]
    private static partial Regex Tv();

    [GeneratedRegex(Start + DvdWords + End, Options)]
    private static partial Regex Dvd();

    [GeneratedRegex(Start + CamWords + "|cam|ts" + End, Options)]
    private static partial Regex Cam();

    [GeneratedRegex(Start + HdrWords + "|(?<dv>dv)" + End, Options)]
    private static partial Regex Hdr();

    [GeneratedRegex(Start + EditionWords + End, Options)]
    private static partial Regex Editions();

    [GeneratedRegex(Start + RevisedWords + End, Options)]
    private static partial Regex Revised();

    [GeneratedRegex(Start + DualWords + End, Options)]
    private static partial Regex Dual();

    [GeneratedRegex(Start + "(?<language>" + LanguageWords + @")(?<sub>[ -]?(sub(bed|s|titles?)?|omu|untertitel|forced))?" + "|(?<sub>(?<language>ger|eng)subs?(bed)?)|(?<sub>omu)" + End, Options)]
    private static partial Regex LanguageNames();

    [GeneratedRegex(@"^[ \-]*(" + FixedWords + "|" + LanguageWords + "|" + DualWords + "|" + RevisedWords + "|" + OtherWords + ")$", Options)]
    private static partial Regex OnlyTag();

    public static bool IsTag(string text) => OnlyTag().IsMatch(text);

    public static int? GetResolution(string tags)
    {
        var match = Resolution().Match(tags);
        if (match.Groups["lines"].Success) return int.Parse(match.Groups["lines"].Value);
        if (match.Groups["width"].Success) return FromSize(int.Parse(match.Groups["width"].Value), int.Parse(match.Groups["height"].Value));
        return UltraHd().IsMatch(tags) ? 2160 : null;
    }

    /// <summary>Kinofilme im Breitformat haben weniger Zeilen, 1920×800 ist trotzdem 1080p.</summary>
    public static int FromSize(int width, int height)
    {
        if (width > 2000 || height > 1200) return 2160;
        if (width > 1300 || height > 740) return 1080;
        if (width > 1050 || height > 580) return 720;
        return height > 490 ? 576 : 480;
    }

    public static VideoSource GetSource(string tags)
    {
        if (Remux().IsMatch(tags)) return VideoSource.Remux;
        if (BluRay().IsMatch(tags)) return VideoSource.BluRay;
        if (Web().Match(tags) is { Success: true } web) return web.Groups["rip"].Success ? VideoSource.WebRip : VideoSource.WebDl;
        if (Tv().IsMatch(tags)) return VideoSource.Tv;
        if (Dvd().IsMatch(tags)) return VideoSource.Dvd;
        return Cam().IsMatch(tags) ? VideoSource.Cam : VideoSource.Unknown;
    }

    public static HdrFormats GetHdr(string tags)
    {
        var formats = HdrFormats.None;
        foreach (Match match in Hdr().Matches(tags))
        {
            if (match.Groups["dv"].Success) formats |= HdrFormats.DolbyVision;
            if (match.Groups["plus"].Success) formats |= HdrFormats.Hdr10Plus;
            if (match.Groups["ten"].Success) formats |= HdrFormats.Hdr10;
            if (match.Groups["hlg"].Success) formats |= HdrFormats.Hlg;
        }

        return formats;
    }

    private static readonly (string Group, string Name)[] EditionNames =
    [
        ("directors", "Director's Cut"), ("final", "Final Cut"), ("ultimate", "Ultimate Edition"), ("extended", "Extended"), ("uncut", "Uncut"),
        ("unrated", "Unrated"), ("theatrical", "Kinofassung"), ("special", "Special Edition"), ("anniversary", "Anniversary Edition"),
        ("criterion", "Criterion"), ("imax", "IMAX"), ("remastered", "Remastered")
    ];

    public static string? GetEdition(string tags)
    {
        var matches = Editions().Matches(tags);
        var names = EditionNames.Where(e => matches.Any(m => m.Groups[e.Group].Success)).Select(e => e.Name).ToList();
        return names.Count == 0 ? null : string.Join(" ", names);
    }

    public static bool IsRevised(string tags) => Revised().IsMatch(tags);

    public static bool IncludesOriginalLanguage(string tags) => Dual().IsMatch(tags);

    public static (List<string> Audio, List<string> Subtitles) GetLanguages(string tags)
    {
        var audio = new List<string>();
        var subtitles = new List<string>();
        foreach (Match match in LanguageNames().Matches(tags))
        {
            if (!match.Groups["language"].Success) continue;

            var target = match.Groups["sub"].Success ? subtitles : audio;
            var code = ToCode(match.Groups["language"].Value);
            if (!target.Contains(code)) target.Add(code);
        }

        return (audio, subtitles);
    }

    private static string ToCode(string word) => word.ToLowerInvariant() switch
    {
        "german" or "deutsch" or "gerdub" or "germandub" => "de",
        "english" or "englisch" => "en",
        "french" or "vff" or "truefrench" => "fr",
        "italian" => "it",
        "spanish" or "spanisch" or "castellano" or "esp" => "es",
        "japanese" or "japanisch" or "jap" => "ja",
        "korean" => "ko",
        "chinese" or "mandarin" => "zh",
        "russian" => "ru",
        "polish" => "pl",
        "dutch" => "nl",
        "turkish" => "tr",
        "swedish" => "sv",
        "danish" => "da",
        "norwegian" => "no",
        "finnish" => "fi",
        "portuguese" => "pt",
        "hindi" => "hi",
        "czech" => "cs",
        "hungarian" => "hu",
        var code => LanguageCodes.Normalize(code)
    };
}
