using System;
using System.DirectoryServices;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public class DomainPasswordPolicyService
{
    private const int DomainPasswordComplexFlag = 1;

    public DomainPasswordPolicyInfo GetDefaultDomainPasswordPolicy(ConnectionSession session)
    {
        if (session is null)
        {
            return new DomainPasswordPolicyInfo
            {
                IsAvailable = false,
                Message = "No authenticated session is available."
            };
        }

        try
        {
            string server = string.IsNullOrWhiteSpace(session.Context.ConnectedServer)
                ? session.Domain
                : session.Context.ConnectedServer;

            using var rootDse = new DirectoryEntry(
                $"LDAP://{server}/RootDSE",
                session.Username,
                session.GetPassword(),
                AuthenticationTypes.Secure);

            string? defaultNamingContext = rootDse.Properties["defaultNamingContext"]?[0]?.ToString();
            if (string.IsNullOrWhiteSpace(defaultNamingContext))
            {
                return new DomainPasswordPolicyInfo
                {
                    Domain = session.Domain,
                    IsAvailable = false,
                    Message = "Domain default naming context was not found."
                };
            }

            using var domainEntry = new DirectoryEntry(
                $"LDAP://{server}/{defaultNamingContext}",
                session.Username,
                session.GetPassword(),
                AuthenticationTypes.Secure);

            int minLength = Math.Abs(ReadInt(domainEntry.Properties["minPwdLength"]?.Value));
            int pwdProperties = ReadInt(domainEntry.Properties["pwdProperties"]?.Value);

            return new DomainPasswordPolicyInfo
            {
                Domain = session.Domain,
                MinimumPasswordLength = minLength,
                ComplexityEnabled = (pwdProperties & DomainPasswordComplexFlag) == DomainPasswordComplexFlag,
                IsAvailable = true,
                Message = ""
            };
        }
        catch (Exception ex)
        {
            return new DomainPasswordPolicyInfo
            {
                Domain = session.Domain,
                IsAvailable = false,
                Message = ex.Message
            };
        }
    }

    private static int ReadInt(object? value)
    {
        if (value is null)
            return 0;

        if (value is int intValue)
            return intValue;

        if (value is long longValue)
            return (int)longValue;

        if (int.TryParse(value.ToString(), out var parsed))
            return parsed;

        return 0;
    }
}
