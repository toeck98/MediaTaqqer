using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Tests.Shared;

/// <summary>Dateizugriff ohne Freigaben, für Tests, in denen es nicht um Zugriffsrechte geht.</summary>
public sealed class TestAccess : IFileAccessPolicy
{
    public static readonly TestAccess Everything = new();
    public static readonly FileOperations Operations = new(Everything);

    public IReadOnlyList<FileRoot> Roots => [];

    public string? GetDenialReason(string path, FileAccessKind kind) => null;

    public string ToDisplayPath(string path) => path;

    public string? FromDisplayPath(string displayPath) => displayPath;
}
