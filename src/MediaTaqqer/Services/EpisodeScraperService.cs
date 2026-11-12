using System.Net;
using System.Text.RegularExpressions;
using HtmlAgilityPack;
using MediaTaqqer.Models;

namespace MediaTaqqer.Services;

public partial class EpisodeScraperService
{
    /// <summary>
    /// Name des benannten HttpClients für wunschliste.de. Primary-Handler (Dekomprimierung) und User-Agent
    /// werden in <c>Program.cs</c> konfiguriert, damit der Scraper keine eigenen Clients/Handler anlegt.
    /// </summary>
    public const string HttpClientName = "wunschliste";

    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars()
        .Concat(['~', '#', '%', '&', '*', '{', '}', ':', '<', '>', '?', '/', '\\', '|', '"'])
        .Distinct()
        .ToArray();

    private readonly IHttpClientFactory _httpClientFactory;

    public EpisodeScraperService(IHttpClientFactory httpClientFactory)
    {
        _httpClientFactory = httpClientFactory;
    }

    public async Task<List<Episode>> ScrapeWunschlisteAsync(string url, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Die URL darf nicht leer sein.", nameof(url));

        var uri = new Uri(url);

        // Der Client gehört der Factory (gepoolte Handler, DNS-Refresh): nicht selbst disposen/neu erzeugen.
        var client = _httpClientFactory.CreateClient(HttpClientName);

        var html = await client.GetStringAsync(uri, ct);
        return ParseWunschlisteHtml(html);
    }

    public List<Episode> ParseWunschlisteHtml(string html)
    {
        var doc = new HtmlDocument();
        doc.LoadHtml(html);

        var episodes = new List<Episode>();

        // wunschliste.de struktur:
        // Entweder modernere tabellenartige Zeilen oder klassisch span.epl1 und span.epl3
        var numberNodes = doc.DocumentNode.SelectNodes("//span[contains(@class, 'epl1')]");
        var nameNodes = doc.DocumentNode.SelectNodes("//span[contains(@class, 'epl3')]");

        if (numberNodes != null && nameNodes != null && numberNodes.Count == nameNodes.Count)
        {
            for (int i = 0; i < numberNodes.Count; i++)
            {
                var rawNum = CleanHtmlText(numberNodes[i].InnerText);
                var rawName = CleanHtmlText(nameNodes[i].InnerText);

                if (int.TryParse(rawNum.Trim().TrimEnd('.'), out var num))
                {
                    episodes.Add(new Episode
                    {
                        EpisodeNumber = num,
                        Title = SanitizeTitle(rawName),
                        Source = EpisodeSource.Wunschliste
                    });
                }
            }
        }
        else
        {
            // Fallback für neuere wunschliste HTML-Strukturen (Tabellen oder List-Items)
            var rows = doc.DocumentNode.SelectNodes("//tr[contains(@class, 'ep-row')] | //div[contains(@class, 'ep-item')] | //li[contains(@class, 'ep-')]");
            if (rows != null)
            {
                int index = 1;
                foreach (var row in rows)
                {
                    var titleNode = row.SelectSingleNode(".//strong | .//a[contains(@class, 'ep-title')]");
                    if (titleNode != null)
                    {
                        var title = SanitizeTitle(CleanHtmlText(titleNode.InnerText));
                        episodes.Add(new Episode
                        {
                            EpisodeNumber = index++,
                            Title = title,
                            Source = EpisodeSource.Wunschliste
                        });
                    }
                }
            }
        }

        return episodes;
    }

    public List<Episode> ParseTextList(string text)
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
                    Title = SanitizeTitle(title),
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
                    Title = SanitizeTitle(title),
                    Source = EpisodeSource.Manual
                });
                autoIndex = num + 1;
                continue;
            }

            // Fallback: Zeile hat keine vorangestellte Nummer -> auto-inkrementieren
            result.Add(new Episode
            {
                EpisodeNumber = autoIndex++,
                Title = SanitizeTitle(trimmed),
                Source = EpisodeSource.Manual
            });
        }

        return result;
    }

    public string ExportToText(IEnumerable<Episode> episodes, int padding = 2)
    {
        return string.Join(Environment.NewLine, episodes.Select(e =>
            $"{e.FormattedEpisodeNumber(padding)}. {e.Title}"));
    }

    public List<Episode> MergeEpisodes(List<Episode> episodes, int firstIndex, int secondIndex)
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

    public List<Episode> CutBefore(List<Episode> episodes, int index)
    {
        if (index < 0 || index >= episodes.Count) return episodes;
        return episodes.Skip(index).ToList();
    }

    public List<Episode> CutAfter(List<Episode> episodes, int index)
    {
        if (index < 0 || index >= episodes.Count) return episodes;
        return episodes.Take(index + 1).ToList();
    }

    public static string SanitizeTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return string.Empty;

        var sanitized = new string(title
            .Select(c => InvalidFileNameChars.Contains(c) ? ' ' : c)
            .ToArray());

        // Mehrfache Leerzeichen zusammenfassen
        sanitized = MultipleSpacesRegex().Replace(sanitized, " ").Trim();
        return sanitized;
    }

    private static string CleanHtmlText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var decoded = WebUtility.HtmlDecode(text);
        return decoded.Trim();
    }

    [GeneratedRegex(@"^(\d+)[.\s-]+(\d+)[.\s:]+(.+)$")]
    private static partial Regex DoubleEpisodeRegex();

    [GeneratedRegex(@"^(\d+)[.\s:]+(.+)$")]
    private static partial Regex SingleEpisodeRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultipleSpacesRegex();
}
