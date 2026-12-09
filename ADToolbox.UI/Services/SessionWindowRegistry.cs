using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Avalonia.Controls;
using ADToolbox.Core.Models;

namespace ADToolbox.UI.Services;

public static class SessionWindowRegistry
{
    private static readonly object Sync = new();
    private static readonly Dictionary<Window, ConnectionSession> WindowToSession = new();

    public static void Register(Window window, ConnectionSession? session)
    {
        if (window is null || session is null)
            return;

        lock (Sync)
        {
            WindowToSession[window] = session;
        }

        window.Closed -= OnWindowClosed;
        window.Closed += OnWindowClosed;
    }

    public static void RegisterFromDataContext(Window window)
    {
        if (window is null)
            return;

        var session = ResolveSession(window.DataContext);
        Register(window, session);
    }

    public static void Unregister(Window window)
    {
        if (window is null)
            return;

        window.Closed -= OnWindowClosed;

        lock (Sync)
        {
            WindowToSession.Remove(window);
        }
    }

    public static void CloseAllForSession(ConnectionSession? session, Window? excludeWindow = null)
    {
        if (session is null)
            return;

        List<Window> windowsToClose;

        lock (Sync)
        {
            windowsToClose = WindowToSession
                .Where(kvp => ReferenceEquals(kvp.Value, session) && !ReferenceEquals(kvp.Key, excludeWindow))
                .Select(kvp => kvp.Key)
                .ToList();
        }

        foreach (var window in windowsToClose)
        {
            try
            {
                if (window.IsVisible)
                {
                    window.Close();
                }
                else
                {
                    Unregister(window);
                }
            }
            catch
            {
                Unregister(window);
            }
        }
    }

    private static void OnWindowClosed(object? sender, EventArgs e)
    {
        if (sender is Window window)
        {
            Unregister(window);
        }
    }

    private static ConnectionSession? ResolveSession(object? dataContext)
    {
        if (dataContext is null)
            return null;

        if (dataContext is ConnectionSession directSession)
            return directSession;

        var type = dataContext.GetType();

        var sessionProperty = type.GetProperty(
            "Session",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        if (sessionProperty?.PropertyType == typeof(ConnectionSession))
        {
            return sessionProperty.GetValue(dataContext) as ConnectionSession;
        }

        var sessionField = type.GetField(
            "_session",
            BindingFlags.NonPublic | BindingFlags.Instance);

        if (sessionField?.FieldType == typeof(ConnectionSession))
        {
            return sessionField.GetValue(dataContext) as ConnectionSession;
        }

        return null;
    }
}
