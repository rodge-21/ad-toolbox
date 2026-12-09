using ADToolbox.Core.Models;

namespace ADToolbox.UI.Services;

public static class GraphSessionRegistry
{
    private static readonly object Sync = new();
    private static MicrosoftGraphSessionContext? _activeSession;

    public static MicrosoftGraphSessionContext? ActiveSession
    {
        get
        {
            lock (Sync)
            {
                return _activeSession is { IsDisposed: false } ? _activeSession : null;
            }
        }
    }

    public static void SetActive(MicrosoftGraphSessionContext? session)
    {
        lock (Sync)
        {
            _activeSession = session is { IsDisposed: false } ? session : null;
        }
    }

    public static void ClearIfCurrent(MicrosoftGraphSessionContext? session)
    {
        lock (Sync)
        {
            if (ReferenceEquals(_activeSession, session))
            {
                _activeSession = null;
            }
        }
    }
}
