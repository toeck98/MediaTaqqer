using MediaTaqqer.Core.FileSystem;
using MediaTaqqer.Core.Naming;

namespace MediaTaqqer.Tests.Shared;

/// <summary>Dateizugriff ohne Einschränkung, für Tests, in denen es nicht um Zugriffsrechte geht.</summary>
/// <param name="rootPath">Freigabe, in der z. B. der Papierkorb liegt.</param>
public sealed class TestAccess(string? rootPath = null) : IFileAccessPolicy
{
    public static readonly TestAccess Everything = new();
    public static readonly FileOperations Operations = new(Everything);

    public IReadOnlyList<FileRoot> Roots { get; } = rootPath == null ? [] : [new FileRoot("Test", rootPath, ReadOnly: false)];

    public static RecycleBin RecycleBinIn(string rootPath, TimeProvider? timeProvider = null, DiskSpace? disks = null) =>
        new(new TestAccess(rootPath), Operations, disks ?? new FakeDisks(), timeProvider);

    public static FileTransfer TransferOn(DiskSpace disks) => new(Everything, Operations, disks);

    /// <summary>Packer, dessen Papierkorb in <paramref name="rootPath"/> liegt.</summary>
    public static FolderPackerService PackerFor(string? rootPath = null) =>
        new(Operations, new RecycleBin(new TestAccess(rootPath), Operations, new FakeDisks()), new FakeDisks(), Everything);

    /// <summary>Läuft bei jeder Prüfung eines Pfads, z. B. um ein hängendes Netzlaufwerk nachzustellen.</summary>
    public Action<string>? OnCheck { get; set; }

    public string? GetDenialReason(string path, FileAccessKind kind)
    {
        OnCheck?.Invoke(path);
        return null;
    }

    public string ToDisplayPath(string path) => path;

    public string? FromDisplayPath(string displayPath) => displayPath;
}
