using Avalonia.Controls;
using ADToolbox.Core.Models;

namespace ADToolbox.UI.Services;

public static class SessionSecurityCoordinator
{
    public static void Disconnect(ConnectionSession? session, Window? initiatorWindow = null)
    {
        if (session is null)
            return;

        // Invalidate session first so operations fail immediately.
        if (session.IsConnected)
        {
            session.Dispose();
        }

        // Then close all tracked windows bound to this session.
        SessionWindowRegistry.CloseAllForSession(session, initiatorWindow);
    }
}
