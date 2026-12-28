using System.Runtime.InteropServices;

namespace MediaTaqqer.Core.FileSystem;

/// <summary>
/// Was <see cref="DriveInfo"/> unter Windows nicht kann: Laufwerke finden, die in einen Ordner eingehängt sind, und den freien
/// Platz von Netzfreigaben (<c>\\nas\serien</c>) nennen.
/// </summary>
internal static class WindowsVolumes
{
    private static readonly IntPtr InvalidHandle = new(-1);

    /// <summary>Alle Laufwerksbuchstaben und Ordner, unter denen lokale Laufwerke erreichbar sind.</summary>
    public static IReadOnlyList<MountPoint> Read()
    {
        var mounts = new List<MountPoint>();
        var name = new char[64];
        var search = FindFirstVolumeW(name, (uint)name.Length);
        if (search == InvalidHandle) return mounts;

        try
        {
            do
            {
                var volume = new string(name, 0, Array.IndexOf(name, '\0'));
                mounts.AddRange(GetPaths(volume).Select(p => new MountPoint(PathText.Normalize(p), volume)));
            }
            while (FindNextVolumeW(search, name, (uint)name.Length));
        }
        finally
        {
            FindVolumeClose(search);
        }

        return mounts;
    }

    private static string[] GetPaths(string volume)
    {
        // Mehrere Pfade stehen hintereinander, jeder endet mit einem Nullzeichen
        var paths = new char[4096];
        return GetVolumePathNamesForVolumeNameW(volume, paths, (uint)paths.Length, out var length)
            ? new string(paths, 0, (int)length).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : [];
    }

    /// <summary>Der Platz, den das eigene Konto nutzen darf. Ein Kontingent ist dabei schon berücksichtigt.</summary>
    public static DiskSize GetSize(string folder) =>
        GetDiskFreeSpaceExW(folder.TrimEnd('\\') + '\\', out var free, out var total, out _)
            ? new DiskSize((long)Math.Min(free, long.MaxValue), (long)Math.Min(total, long.MaxValue))
            : default;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr FindFirstVolumeW([Out] char[] volumeName, uint length);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindNextVolumeW(IntPtr search, [Out] char[] volumeName, uint length);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FindVolumeClose(IntPtr search);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetVolumePathNamesForVolumeNameW(string volumeName, [Out] char[] pathNames, uint length, out uint returnedLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceExW(string folder, out ulong freeForCaller, out ulong total, out ulong totalFree);
}
