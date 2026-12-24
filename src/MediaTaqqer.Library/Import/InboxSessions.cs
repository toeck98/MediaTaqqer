using System.Collections.Concurrent;

namespace MediaTaqqer.Library.Import;

/// <summary>Je Eingangsordner eine eigene Liste, damit die Überwachung des einen nicht die Entscheidungen im anderen verdrängt.</summary>
public sealed class InboxSessions(Func<InboxSession> create)
{
    private readonly ConcurrentDictionary<string, Lazy<InboxSession>> _sessions = new();

    public InboxSession Get(string inboxPath) => _sessions.GetOrAdd(inboxPath, _ => new Lazy<InboxSession>(create)).Value;

    /// <summary>Alle bisher eingelesenen Listen.</summary>
    public IReadOnlyList<InboxSession> All => _sessions.Values.Select(s => s.Value).Where(s => s.ReadAt != null).ToList();
}
