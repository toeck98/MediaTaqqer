using System.Text.RegularExpressions;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Liest <c>/proc/self/mountinfo</c>. Anders als <see cref="DriveInfo"/> nennt die Datei zu jedem Einhängepunkt die
/// Gerätenummer, an der sich zwei Bind-Mounts derselben Platte erkennen lassen.
/// </summary>
internal static partial class LinuxMounts
{
    private const string MountInfoPath = "/proc/self/mountinfo";

    /// <exception cref="IOException">Die Liste ist nicht lesbar.</exception>
    public static IReadOnlyList<MountPoint> Read() => Parse(File.ReadAllText(MountInfoPath));

    /// <summary>Aufbau einer Zeile: <c>36 35 98:0 /ordner /media/platte1 rw,noatime - ext4 /dev/sdb1 rw</c></summary>
    public static IReadOnlyList<MountPoint> Parse(string mountInfo)
    {
        var mounts = new Dictionary<string, MountPoint>(StringComparer.Ordinal);
        foreach (var line in mountInfo.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split(' ');
            if (fields.Length < 5) continue;

            // Liegen mehrere übereinander, ist nur der zuletzt eingehängte sichtbar
            var path = Unescape(fields[4]);
            mounts[path] = new MountPoint(path, fields[2]);
        }

        return [.. mounts.Values];
    }

    /// <summary>Leerzeichen, Tabulator, Zeilenumbruch und „\“ stehen als Oktalzahl in der Liste, z. B. <c>\040</c>.</summary>
    private static string Unescape(string text) => OctalCode().Replace(text, m => ((char)Convert.ToInt32(m.Groups[1].Value, 8)).ToString());

    [GeneratedRegex(@"\\([0-7]{3})")]
    private static partial Regex OctalCode();
}
