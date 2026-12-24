using System.Text.RegularExpressions;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Core.Matching;

/// <summary>Episodenlisten als Text lesen und schreiben sowie zusammenfassen und kürzen.</summary>
public static partial class EpisodeListText
{
    public static List<Episode> Parse(string text)
    {
        var result = new List<Episode>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        var lines = text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        int autoIndex = 1;

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;

            // Prüfe auf Format: "01. Titel" oder "001.-002. Titel" oder "01-02. Titel"
            var matchDouble = DoubleEpisodeRegex().Match(trimmed);
            if (matchDouble.Success)
            {
                int num1 = int.Parse(matchDouble.Groups[1].Value);
                int num2 = int.Parse(matchDouble.Groups[2].Value);
                string title = matchDouble.Groups[3].Value.Trim();

                result.Add(new Episode
                {
                    EpisodeNumber = num1,
                    SecondEpisodeNumber = num2,
                    Title = FileNameSanitizer.SanitizeTitle(title),
                    Source = EpisodeSource.Manual
                });
                autoIndex = num2 + 1;
                continue;
            }

            var matchSingle = SingleEpisodeRegex().Match(trimmed);
            if (matchSingle.Success)
            {
                int num = int.Parse(matchSingle.Groups[1].Value);
                string title = matchSingle.Groups[2].Value.Trim();

                result.Add(new Episode
                {
                    EpisodeNumber = num,
                    Title = FileNameSanitizer.SanitizeTitle(title),
                    Source = EpisodeSource.Manual
                });
                autoIndex = num + 1;
                continue;
            }

            // Fallback: Zeile hat keine vorangestellte Nummer -> auto-inkrementieren
            result.Add(new Episode
            {
                EpisodeNumber = autoIndex++,
                Title = FileNameSanitizer.SanitizeTitle(trimmed),
                Source = EpisodeSource.Manual
            });
        }

        return result;
    }

    public static string Format(IEnumerable<Episode> episodes, int padding = 2)
    {
        return string.Join(Environment.NewLine, episodes.Select(e =>
            $"{e.FormattedEpisodeNumber(padding)}. {e.Title}"));
    }

    public static List<Episode> Merge(List<Episode> episodes, int firstIndex, int secondIndex)
    {
        if (firstIndex < 0 || secondIndex < 0 || firstIndex >= episodes.Count || secondIndex >= episodes.Count || firstIndex == secondIndex)
            return episodes;

        var minIdx = Math.Min(firstIndex, secondIndex);
        var maxIdx = Math.Max(firstIndex, secondIndex);

        var first = episodes[minIdx];
        var second = episodes[maxIdx];

        var combinedNumber = second.SecondEpisodeNumber ?? second.EpisodeNumber;
        var combinedTitle = $"{first.Title} & {second.Title}";

        var merged = new Episode
        {
            EpisodeNumber = first.EpisodeNumber,
            SecondEpisodeNumber = combinedNumber,
            SeasonNumber = first.SeasonNumber,
            Title = combinedTitle,
            Source = first.Source
        };

        var newList = new List<Episode>(episodes);
        newList.RemoveAt(maxIdx);
        newList[minIdx] = merged;

        return newList;
    }

    public static List<Episode> CutBefore(List<Episode> episodes, int index)
    {
        if (index < 0 || index >= episodes.Count) return episodes;
        return episodes.Skip(index).ToList();
    }

    public static List<Episode> CutAfter(List<Episode> episodes, int index)
    {
        if (index < 0 || index >= episodes.Count) return episodes;
        return episodes.Take(index + 1).ToList();
    }

    [GeneratedRegex(@"^(\d+)[.\s-]+(\d+)[.\s:]+(.+)$")]
    private static partial Regex DoubleEpisodeRegex();

    [GeneratedRegex(@"^(\d+)[.\s:]+(.+)$")]
    private static partial Regex SingleEpisodeRegex();
}
