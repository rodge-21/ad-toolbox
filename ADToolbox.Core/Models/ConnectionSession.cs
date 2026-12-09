using System;
using System.DirectoryServices.AccountManagement;

namespace ADToolbox.Core.Models;

public class ConnectionSession : IDisposable
{
    public string Domain { get; }

    public string Username { get; }

    private readonly string _password;

    public bool IsConnected { get; private set; }

    public PrincipalContext Context { get; }

    public ConnectionSession(
        string domain,
        string username,
        string password)
    {
        Domain = domain;
        Username = username;
        _password = password;

        Context =
            new PrincipalContext(
                ContextType.Domain,
                domain,
                username,
                password);

        IsConnected = true;
    }

    /// <summary>
    /// Get the stored password for authenticated DirectoryEntry operations
    /// </summary>
    public string GetPassword() => _password;

    public void Dispose()
    {
        Context.Dispose();
        IsConnected = false;
    }
}