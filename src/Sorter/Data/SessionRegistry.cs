namespace Sorter.Data;

/// <summary>Active sessions other than the asking one, and how many files they took from the current scan.</summary>
public readonly record struct OtherSessions(int Count, int TakenFiles);

/// <summary>
/// Sorting sessions and how many files each took from the current scan. A session is a browser tab,
/// identified by an id kept in its session storage, so reloading the page keeps the session.
/// </summary>
public class SessionRegistry
{
    private readonly object _lock = new();
    private readonly Dictionary<string, Entry> _sessions = [];

    /// <summary>Raised after every change, outside the lock and on the thread of the session that made it.</summary>
    public event Action? Changed;

    /// <summary>A page of the session was opened. A duplicated tab shares the session, so pages are counted.</summary>
    public void Attach(string sessionId)
    {
        lock (_lock) GetOrAdd(sessionId).Pages++;
        Changed?.Invoke();
    }

    public void Detach(string sessionId)
    {
        lock (_lock)
        {
            if (!_sessions.TryGetValue(sessionId, out Entry? entry)) return;
            entry.Pages = Math.Max(0, entry.Pages - 1);
            // kept with its files while detached, a reload detaches and attaches again
            if (entry.Pages == 0 && entry.TakenFiles == 0) _sessions.Remove(sessionId);
        }
        Changed?.Invoke();
    }

    public void RecordTakenFile(string sessionId)
    {
        lock (_lock) GetOrAdd(sessionId).TakenFiles++;
        Changed?.Invoke();
    }

    /// <summary>After a new scan the file indexes start over, closed sessions are forgotten.</summary>
    public void ResetTakenFiles()
    {
        lock (_lock)
        {
            foreach (var (sessionId, entry) in _sessions.ToList())
            {
                if (entry.Pages == 0) _sessions.Remove(sessionId);
                else entry.TakenFiles = 0;
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Only sessions with an open page that already took a file, an idle tab isn't sorting anything.</summary>
    public OtherSessions GetOtherSessions(string sessionId)
    {
        lock (_lock)
        {
            var others = _sessions
                .Where(pair => pair.Key != sessionId && pair.Value.Pages > 0 && pair.Value.TakenFiles > 0)
                .Select(pair => pair.Value)
                .ToList();
            return new OtherSessions(others.Count, others.Sum(entry => entry.TakenFiles));
        }
    }

    private Entry GetOrAdd(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out Entry? entry))
        {
            entry = new Entry();
            _sessions[sessionId] = entry;
        }
        return entry;
    }

    private sealed class Entry
    {
        public int Pages;
        public int TakenFiles;
    }
}
