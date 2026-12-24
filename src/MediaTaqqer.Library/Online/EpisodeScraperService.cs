using System.Net;
using HtmlAgilityPack;
using MediaTaqqer.Core.Media;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Library.Online;

public class EpisodeScraperService
{
    /// <summary>
    /// Name des benannten HttpClients für wunschliste.de. Primary-Handler (Dekomprimierung) und User-Agent
    /// werden in <c>Program.cs</c> konfiguriert, damit der Scraper keine eigenen Clients/Handler anlegt.
    /// </summary>
    public const string HttpClientName = "wunschliste";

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
                        Title = FileNameSanitizer.SanitizeTitle(rawName),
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
                        var title = FileNameSanitizer.SanitizeTitle(CleanHtmlText(titleNode.InnerText));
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

    private static string CleanHtmlText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var decoded = WebUtility.HtmlDecode(text);
        return decoded.Trim();
    }
}
