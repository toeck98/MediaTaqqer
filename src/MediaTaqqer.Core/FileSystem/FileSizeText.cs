using System.Globalization;

namespace MediaTaqqer.Core.FileSystem;

public static class FileSizeText
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    /// <summary>Größe in der passenden Einheit, z. B. „1,4 GB“.</summary>
    public static string Format(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return string.Create(German, $"{value.ToString(unit < 2 ? "0" : "0.#", German)} {Units[unit]}");
    }
}
