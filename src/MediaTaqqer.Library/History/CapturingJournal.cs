using MediaTaqqer.Core.FileSystem;

namespace MediaTaqqer.Library.History;

/// <summary>Reicht alles weiter und merkt sich die Nummer der Änderung, um sie bei einem Fehler wieder zu streichen.</summary>
internal sealed class CapturingJournal(IChangeJournal inner, Action<long> onBegin) : IChangeJournal
{
    public long Begin(FileChange change)
    {
        var id = inner.Begin(change);
        onBegin(id);
        return id;
    }

    public void Complete(long changeId) => inner.Complete(changeId);
    public void Discard(long changeId) => inner.Discard(changeId);
}
