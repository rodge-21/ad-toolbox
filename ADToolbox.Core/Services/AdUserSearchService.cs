using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Channels;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

public enum SearchProperty
{
    SamAccountName,
    DisplayName,
    Email,
    Any
}

public enum ObjectType
{
    Users,
    Groups,
    Computers
}

public enum ProgressiveSearchTerminalStatus
{
    Completed,
    Canceled,
    AdConnectionOrAuthenticationFailure,
    PartialFailureAfterResults,
    PrimarySearchFailureFallbackSucceeded,
    CompleteFailure
}

public readonly record struct ProgressiveSearchSignal(
    string SearchKind,
    string Query,
    ProgressiveSearchTerminalStatus Status,
    int ProducedCount,
    long ElapsedMs,
    string Message);

public class AdUserSearchService
{
    private const bool UseDirectorySearcherForSamPrefixExperiment = true;
    private static int _firstUserQueryAdPathLogged;
    private int _rmojaUsersBenchmarkCount;
    public long LastSearchUsersWithFallbackLatencyMs { get; private set; }
    public long LastSearchComputersExactLatencyMs { get; private set; }
    public long LastSearchComputersPartialLatencyMs { get; private set; }
    private static readonly TimeSpan UserSearchCacheTtl = TimeSpan.FromSeconds(45);
    private readonly ConcurrentDictionary<string, (DateTimeOffset CachedAt, List<UserInfo> Results)> _userSearchCache =
        new(StringComparer.OrdinalIgnoreCase);

    public void WarmupUserSearchPath(PrincipalContext context)
    {
        var timer = Stopwatch.StartNew();
        var logFile = Path.Combine(Path.GetTempPath(), "ADToolbox_Timing.txt");

        try
        {
            using var warmupFilter = new UserPrincipal(context)
            {
                SamAccountName = "__adtoolbox_warmup__"
            };

            using var warmupSearcher = new PrincipalSearcher(warmupFilter);
            _ = warmupSearcher.FindOne();
        }
        catch
        {
            // Best-effort warmup only.
        }
        finally
        {
            timer.Stop();
            File.AppendAllText(
                logFile,
                $"[USER_SEARCH_WARMUP] UTC={DateTime.UtcNow:O} LatencyMs={timer.ElapsedMilliseconds}{Environment.NewLine}");
        }
    }

    public void WarmupComputerSearchPath(PrincipalContext context)
    {
        var timer = Stopwatch.StartNew();

        try
        {
            using var warmupFilter = new ComputerPrincipal(context)
            {
                SamAccountName = "__adtoolbox_warmup__$"
            };

            using var warmupSearcher = new PrincipalSearcher(warmupFilter);
            _ = warmupSearcher.FindOne();
        }
        catch
        {
            // Best-effort warmup only.
        }
        finally
        {
            timer.Stop();
        }
    }

    public GroupInfo? SearchGroup(PrincipalContext context, string samAccountName)
    {
        if (string.IsNullOrWhiteSpace(samAccountName))
            return null;

        using var groupFilter = new GroupPrincipal(context)
        {
            SamAccountName = samAccountName
        };

        using var searcher = new PrincipalSearcher(groupFilter);
        var group = searcher.FindOne() as GroupPrincipal;
        if (group is null)
            return null;

        var result = new GroupInfo
        {
            DisplayName = group.DisplayName ?? group.Name ?? samAccountName,
            SamAccountName = group.SamAccountName ?? samAccountName,
            DistinguishedName = group.DistinguishedName ?? string.Empty,
            Description = group.Description ?? string.Empty,
            GroupType = "Security"
        };

        try
        {
            foreach (var member in group.GetMembers(true))
            {
                if (!string.IsNullOrWhiteSpace(member.DistinguishedName))
                {
                    result.Members.Add(member.DistinguishedName);
                }
            }
        }
        catch
        {
            // Keep partial group data even if member enumeration fails.
        }

        result.MemberCount = result.Members.Count;
        return result;
    }

    /// <summary>
    /// Escapes special characters in LDAP filter values to prevent filter injection.
    /// </summary>
    private static string EscapeLdapFilter(string value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var escapedChars = new[] { '\\', '*', '(', ')', '\u0000' };
        var result = value;
        
        foreach (var ch in escapedChars)
            result = result.Replace(ch.ToString(), $"\\{(int)ch:x2}");
        
        return result;
    }

    private static DirectoryEntry CreateDirectorySearchRoot(
        PrincipalContext context,
        string? bindUsername = null,
        string? bindPassword = null)
    {
        if (string.IsNullOrWhiteSpace(context.ConnectedServer))
            return new DirectoryEntry();

        string ldapPath = $"LDAP://{context.ConnectedServer}";

        if (string.IsNullOrWhiteSpace(bindUsername) && bindPassword is null)
        {
            if (TryGetPrincipalContextCredentials(context, out var contextUsername, out var contextPassword) &&
                !string.IsNullOrWhiteSpace(contextUsername) &&
                contextPassword is not null)
            {
                bindUsername = contextUsername;
                bindPassword = contextPassword;
            }
        }

        if (!string.IsNullOrWhiteSpace(bindUsername) && bindPassword is not null)
        {
            var candidates = BuildBindUsernameCandidates(context, bindUsername);
            Exception? lastEx = null;

            foreach (var candidate in candidates)
            {
                DirectoryEntry? entry = null;
                try
                {
                    using var rootDse = new DirectoryEntry(
                        $"{ldapPath}/RootDSE",
                        candidate,
                        bindPassword,
                        AuthenticationTypes.Secure | AuthenticationTypes.ServerBind);

                    var defaultNamingContext =
                        rootDse.Properties["defaultNamingContext"]?.Value?.ToString();

                    if (string.IsNullOrWhiteSpace(defaultNamingContext))
                        throw new InvalidOperationException($"RootDSE defaultNamingContext is empty for '{ldapPath}/RootDSE'.");

                    var searchPath = $"{ldapPath}/{defaultNamingContext}";

                    entry = new DirectoryEntry(
                        searchPath,
                        candidate,
                        bindPassword,
                        AuthenticationTypes.Secure | AuthenticationTypes.ServerBind);

                    _ = entry.NativeObject;
                    return entry;
                }
                catch (Exception ex)
                {
                    lastEx = ex;
                    entry?.Dispose();
                }
            }

            var candidateList = string.Join(", ", candidates);
            throw new InvalidOperationException(
                $"Authenticated LDAP bind failed for '{bindUsername}'. Tried: [{candidateList}]",
                lastEx);
        }

        using var processRootDse = new DirectoryEntry(
            $"{ldapPath}/RootDSE",
            null,
            null,
            AuthenticationTypes.Secure | AuthenticationTypes.ServerBind);

        var processDefaultNamingContext =
            processRootDse.Properties["defaultNamingContext"]?.Value?.ToString();

        if (string.IsNullOrWhiteSpace(processDefaultNamingContext))
            throw new InvalidOperationException($"RootDSE defaultNamingContext is empty for '{ldapPath}/RootDSE'.");

        return new DirectoryEntry($"{ldapPath}/{processDefaultNamingContext}");
    }

    private static bool TryGetPrincipalContextCredentials(
        PrincipalContext context,
        out string? username,
        out string? password)
    {
        username = null;
        password = null;

        try
        {
            var contextType = context.GetType();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;

            string? ReadStringField(params string[] names)
            {
                foreach (var name in names)
                {
                    var field = contextType.GetField(name, flags);
                    if (field?.GetValue(context) is string value && !string.IsNullOrWhiteSpace(value))
                        return value;
                }

                return null;
            }

            username = ReadStringField("_username", "username", "m_username", "userName");
            password = ReadStringField("_password", "password", "m_password");
            return !string.IsNullOrWhiteSpace(username) && password is not null;
        }
        catch
        {
            return false;
        }
    }

    private static List<string> BuildBindUsernameCandidates(PrincipalContext context, string bindUsername)
    {
        var candidates = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var trimmed = bindUsername.Trim();

        if (string.IsNullOrWhiteSpace(trimmed))
            return candidates;

        void AddCandidate(string candidate)
        {
            if (!string.IsNullOrWhiteSpace(candidate) && seen.Add(candidate))
                candidates.Add(candidate);
        }

        AddCandidate(trimmed);

        if (trimmed.Contains("\\") || trimmed.Contains('@'))
            return candidates;

        var domain = context.Name?.Trim() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(domain))
        {
            AddCandidate($"{trimmed}@{domain}");
            AddCandidate($"{domain}\\{trimmed}");

            var netbiosLike = domain.Split('.')[0];
            if (!string.IsNullOrWhiteSpace(netbiosLike) &&
                !string.Equals(netbiosLike, domain, StringComparison.OrdinalIgnoreCase))
            {
                AddCandidate($"{netbiosLike}\\{trimmed}");
            }
        }

        return candidates;
    }

    private static string GetSearchResultProperty(SearchResult result, string propertyName)
    {
        if (!result.Properties.Contains(propertyName) || result.Properties[propertyName].Count == 0)
            return string.Empty;

        return result.Properties[propertyName][0]?.ToString() ?? string.Empty;
    }

    private static bool TryGetSearchResultInt64(SearchResult result, string propertyName, out long value)
    {
        value = 0;
        if (!result.Properties.Contains(propertyName) || result.Properties[propertyName].Count == 0)
            return false;

        var raw = result.Properties[propertyName][0];
        if (raw is null)
            return false;

        return long.TryParse(raw.ToString(), out value);
    }

    private static bool TryGetSearchResultInt32(SearchResult result, string propertyName, out int value)
    {
        value = 0;
        if (!result.Properties.Contains(propertyName) || result.Properties[propertyName].Count == 0)
            return false;

        var raw = result.Properties[propertyName][0];
        if (raw is null)
            return false;

        return int.TryParse(raw.ToString(), out value);
    }

    private static UserInfo? TryMapUser(SearchResult result)
    {
        var sam = GetSearchResultProperty(result, "sAMAccountName");
        var distinguishedName = GetSearchResultProperty(result, "distinguishedName");

        if (string.IsNullOrWhiteSpace(sam) && string.IsNullOrWhiteSpace(distinguishedName))
            return null;

        var displayName = GetSearchResultProperty(result, "displayName");
        var enabled = TryGetSearchResultInt32(result, "userAccountControl", out var userAccountControl)
            ? (userAccountControl & 0x2) == 0
            : false;
        var isLocked = TryGetSearchResultInt64(result, "lockoutTime", out var lockoutTime) && lockoutTime > 0;

        return new UserInfo
        {
            DisplayName = displayName,
            SamAccountName = sam,
            DistinguishedName = distinguishedName,
            Enabled = enabled,
            IsAccountLocked = isLocked
        };
    }

    public UserInfo? FindUser(
        PrincipalContext context,
        string username)
    {
        var totalTimer = Stopwatch.StartNew();

        using var userFilter =
            new UserPrincipal(context)
            {
                SamAccountName = username
            };

        Console.WriteLine(
            $"User filter created: {totalTimer.ElapsedMilliseconds} ms");

        using var searcher =
            new PrincipalSearcher(userFilter);

        Console.WriteLine(
            $"Searcher created: {totalTimer.ElapsedMilliseconds} ms");

        using var user =
            searcher.FindOne() as UserPrincipal;

        Console.WriteLine(
            $"FindOne completed: {totalTimer.ElapsedMilliseconds} ms");

        if (user is null)
        {
            totalTimer.Stop();

            Console.WriteLine(
                $"User not found. Total: {totalTimer.ElapsedMilliseconds} ms");

            return null;
        }

        var result = new UserInfo
        {
            DisplayName =
                user.DisplayName ?? string.Empty,

            SamAccountName =
                user.SamAccountName ?? string.Empty,

            UserPrincipalName =
                user.UserPrincipalName ?? string.Empty,

            DistinguishedName =
                user.DistinguishedName ?? string.Empty,

            Email =
                user.EmailAddress ?? string.Empty,

            Enabled =
                user.Enabled ?? false,

            IsAccountLocked =
                user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now,

            IsPasswordExpired =
                IsPasswordExpired(user),

            PasswordExpirationDate =
                CalculatePasswordExpirationDate(user, null)
        };

        totalTimer.Stop();

        Console.WriteLine(
            $"Properties retrieved. Total: {totalTimer.ElapsedMilliseconds} ms");

        return result;
    }

    public UserInfo? SearchUser(
        PrincipalContext context,
        string searchTerm,
        SearchProperty searchBy = SearchProperty.SamAccountName)
    {
        var totalTimer = Stopwatch.StartNew();

        try
        {
            UserPrincipal? foundUser = null;

            // First attempt with specified search property
            using (var userFilter = new UserPrincipal(context))
            {
                switch (searchBy)
                {
                    case SearchProperty.SamAccountName:
                        userFilter.SamAccountName = searchTerm;
                        break;

                    case SearchProperty.DisplayName:
                        userFilter.DisplayName = $"*{searchTerm}*";
                        break;

                    case SearchProperty.Email:
                        userFilter.EmailAddress = $"*{searchTerm}*";
                        break;

                    case SearchProperty.Any:
                        userFilter.SamAccountName = searchTerm;
                        break;
                }

                using var searcher = new PrincipalSearcher(userFilter);

                Console.WriteLine(
                    $"Searcher created for {searchBy}: {totalTimer.ElapsedMilliseconds} ms");

                foundUser = searcher.FindOne() as UserPrincipal;
            }

            Console.WriteLine(
                $"FindOne completed: {totalTimer.ElapsedMilliseconds} ms");

            // If not found and searching by "Any", try display name
            if (foundUser is null && searchBy == SearchProperty.Any)
            {
                using (var userFilter = new UserPrincipal(context))
                {
                    userFilter.DisplayName = $"*{searchTerm}*";

                    using var searcher = new PrincipalSearcher(userFilter);
                    foundUser = searcher.FindOne() as UserPrincipal;
                }
            }

            if (foundUser is null)
            {
                totalTimer.Stop();
                Console.WriteLine(
                    $"User not found. Total: {totalTimer.ElapsedMilliseconds} ms");
                return null;
            }

            var result = new UserInfo
            {
                DisplayName =
                    foundUser.DisplayName ?? string.Empty,

                SamAccountName =
                    foundUser.SamAccountName ?? string.Empty,

                UserPrincipalName =
                    foundUser.UserPrincipalName ?? string.Empty,

                DistinguishedName =
                    foundUser.DistinguishedName ?? string.Empty,

                Email =
                    foundUser.EmailAddress ?? string.Empty,

                Enabled =
                    foundUser.Enabled ?? false,

                IsAccountLocked =
                    foundUser.AccountLockoutTime.HasValue && foundUser.AccountLockoutTime.Value > DateTime.Now,

                IsPasswordExpired =
                    IsPasswordExpired(foundUser),

                PasswordExpirationDate =
                    CalculatePasswordExpirationDate(foundUser, null)
            };

            foundUser.Dispose();

            totalTimer.Stop();

            Console.WriteLine(
                $"Properties retrieved. Total: {totalTimer.ElapsedMilliseconds} ms");

            return result;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            Console.WriteLine(
                $"Search error: {ex.Message}. Total: {totalTimer.ElapsedMilliseconds} ms");
            throw;
        }
    }

    public UserInfo? SearchUserSmartWildcard(
        PrincipalContext context,
        string searchTerm)
    {
        var totalTimer = Stopwatch.StartNew();

        try
        {
            UserPrincipal? foundUser = null;
            string trimmedTerm = searchTerm.Trim();

            // Strategy 1: Try exact SAM match (fastest)
            using (var userFilter = new UserPrincipal(context))
            {
                userFilter.SamAccountName = trimmedTerm;

                using var searcher = new PrincipalSearcher(userFilter);
                foundUser = searcher.FindOne() as UserPrincipal;

                Console.WriteLine(
                    $"SAM search (exact): {totalTimer.ElapsedMilliseconds} ms");
            }

            // Strategy 2: Try Display Name wildcard
            if (foundUser is null)
            {
                using (var userFilter = new UserPrincipal(context))
                {
                    userFilter.DisplayName = $"*{trimmedTerm}*";

                    using var searcher = new PrincipalSearcher(userFilter);
                    foundUser = searcher.FindOne() as UserPrincipal;

                    Console.WriteLine(
                        $"Display Name search (wildcard): {totalTimer.ElapsedMilliseconds} ms");
                }
            }

            // Strategy 3: Try Email wildcard
            if (foundUser is null)
            {
                using (var userFilter = new UserPrincipal(context))
                {
                    userFilter.EmailAddress = $"*{trimmedTerm}*";

                    using var searcher = new PrincipalSearcher(userFilter);
                    foundUser = searcher.FindOne() as UserPrincipal;

                    Console.WriteLine(
                        $"Email search (wildcard): {totalTimer.ElapsedMilliseconds} ms");
                }
            }

            if (foundUser is null)
            {
                totalTimer.Stop();
                Console.WriteLine(
                    $"User not found. Total: {totalTimer.ElapsedMilliseconds} ms");
                return null;
            }

            var result = new UserInfo
            {
                DisplayName =
                    foundUser.DisplayName ?? string.Empty,

                SamAccountName =
                    foundUser.SamAccountName ?? string.Empty,

                UserPrincipalName =
                    foundUser.UserPrincipalName ?? string.Empty,

                DistinguishedName =
                    foundUser.DistinguishedName ?? string.Empty,

                Email =
                    foundUser.EmailAddress ?? string.Empty,

                Enabled =
                    foundUser.Enabled ?? false,

                IsAccountLocked =
                    foundUser.AccountLockoutTime.HasValue && foundUser.AccountLockoutTime.Value > DateTime.Now,

                IsPasswordExpired =
                    IsPasswordExpired(foundUser),

                PasswordExpirationDate =
                    CalculatePasswordExpirationDate(foundUser, null)
            };

            foundUser.Dispose();

            totalTimer.Stop();

            Console.WriteLine(
                $"Properties retrieved. Total: {totalTimer.ElapsedMilliseconds} ms");

            return result;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            Console.WriteLine(
                $"Search error: {ex.Message}. Total: {totalTimer.ElapsedMilliseconds} ms");
            throw;
        }
    }

    public List<UserInfo> SearchUsersMultiple(
        PrincipalContext context,
        string searchTerm)
    {
        var results = new List<UserInfo>();
        var totalTimer = Stopwatch.StartNew();

        try
        {
            string trimmedTerm = searchTerm.Trim();
            int resultLimit = 50; // Stop after 50 results

            // Strategy 1: Try SAM match with wildcard (usually fastest and most relevant)
            using (var userFilter = new UserPrincipal(context))
            {
                userFilter.SamAccountName = $"*{trimmedTerm}*";

                using var searcher = new PrincipalSearcher(userFilter);
                var allMatches = searcher.FindAll();

                foreach (var match in allMatches)
                {
                    if (results.Count >= resultLimit)
                        break;

                    try
                    {
                        if (match is UserPrincipal user)
                        {
                            var userInfo = new UserInfo
                            {
                                DisplayName = user.DisplayName ?? string.Empty,
                                SamAccountName = user.SamAccountName ?? string.Empty,
                                UserPrincipalName = user.UserPrincipalName ?? string.Empty,
                                DistinguishedName = user.DistinguishedName ?? string.Empty,
                                Email = user.EmailAddress ?? string.Empty,
                                Enabled = user.Enabled ?? false,
                                IsAccountLocked = user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now
                                // NOTE: Password expiration NOT calculated here - only in SearchUser/FindUser
                                // Calculating for 50 users would mean 50 LDAP queries, slowing search significantly
                            };
                            results.Add(userInfo);
                        }
                    }
                    finally
                    {
                        (match as IDisposable)?.Dispose();
                    }
                }
            }

            Console.WriteLine(
                $"SAM wildcard search: {totalTimer.ElapsedMilliseconds} ms, Found: {results.Count}");

            // Strategy 2: Try Display Name wildcard ONLY if no SAM matches found
            if (results.Count == 0)
            {
                using (var userFilter = new UserPrincipal(context))
                {
                    userFilter.DisplayName = $"*{trimmedTerm}*";

                    using var searcher = new PrincipalSearcher(userFilter);
                    var allMatches = searcher.FindAll();

                    foreach (var match in allMatches)
                    {
                        if (results.Count >= resultLimit)
                            break;

                        try
                        {
                            if (match is UserPrincipal user)
                            {
                                var userInfo = new UserInfo
                                {
                                    DisplayName = user.DisplayName ?? string.Empty,
                                    SamAccountName = user.SamAccountName ?? string.Empty,
                                    UserPrincipalName = user.UserPrincipalName ?? string.Empty,
                                    DistinguishedName = user.DistinguishedName ?? string.Empty,
                                    Email = user.EmailAddress ?? string.Empty,
                                    Enabled = user.Enabled ?? false,
                                    IsAccountLocked = user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now
                                    // NOTE: Password expiration NOT calculated here - only in SearchUser/FindUser
                                    // Calculating for 50 users would mean 50 LDAP queries, slowing search significantly
                                };
                                results.Add(userInfo);
                            }
                        }
                        finally
                        {
                            (match as IDisposable)?.Dispose();
                        }
                    }
                }

                Console.WriteLine(
                    $"DisplayName wildcard search: {totalTimer.ElapsedMilliseconds} ms, Found: {results.Count}");
            }

            totalTimer.Stop();
            Console.WriteLine($"Multi-user search completed: {totalTimer.ElapsedMilliseconds} ms, Total results: {results.Count}");

            return results;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            Console.WriteLine($"Multi-user search error: {ex.Message}. Total: {totalTimer.ElapsedMilliseconds} ms");
            return results;
        }
    }

    public List<UserInfo> SearchUsersExact(
        PrincipalContext context,
        string searchTerm)
    {
        var results = new List<UserInfo>();
        var timer = Stopwatch.StartNew();
        var logFile = Path.Combine(Path.GetTempPath(), "ADToolbox_Timing.txt");
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"\n{'='} SearchUsersExact (PrincipalSearcher - inline filter): {searchTerm} {'='}");

        try
        {
            string trimmedTerm = searchTerm.Trim();
            sb.AppendLine($"[1] Start: 0 ms");

            using var user =
                UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, trimmedTerm) ??
                UserPrincipal.FindByIdentity(context, IdentityType.Name, trimmedTerm);
            sb.AppendLine($"[2] FindByIdentity() completed: {timer.ElapsedMilliseconds} ms");

            if (user is not null)
            {
                var userInfo = new UserInfo
                {
                    DisplayName = user.DisplayName ?? string.Empty,
                    SamAccountName = user.SamAccountName ?? string.Empty,
                    DistinguishedName = user.DistinguishedName ?? string.Empty
                };
                sb.AppendLine($"[3] Props accessed: {timer.ElapsedMilliseconds} ms");
                results.Add(userInfo);
            }

            timer.Stop();
            sb.AppendLine($"[TOTAL] {timer.ElapsedMilliseconds} ms ✅");
            File.AppendAllText(logFile, sb.ToString());
            return results;
        }
        catch (Exception ex)
        {
            sb.AppendLine($"ERROR: {ex.Message}");
            File.AppendAllText(logFile, sb.ToString());
            return results;
        }
    }

    public List<UserInfo> SearchUsersPartial(
        PrincipalContext context,
        string searchTerm,
        int resultLimit = 50,
        bool includeContainsMatch = true)
    {
        var results = new List<UserInfo>();
        var totalTimer = Stopwatch.StartNew();
        var logFile = Path.GetTempPath();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"\n{'='} SearchUsersPartial (PrincipalSearcher): {searchTerm} {'='}");

        try
        {
            string trimmedTerm = searchTerm.Trim();
            sb.AppendLine($"[1] Start: 0 ms");

            if (TryGetCachedUsers($"sam:{resultLimit}:{includeContainsMatch}::{trimmedTerm}", out var cachedResults))
            {
                results.AddRange(cachedResults);
                totalTimer.Stop();
                sb.AppendLine("[2] Cache hit ✅");
                sb.AppendLine($"[TOTAL] {totalTimer.ElapsedMilliseconds} ms ✅ Found: {results.Count}");
                File.AppendAllText(logFile, sb.ToString());
                return results;
            }

            results = SearchUsersPartialWithPrincipalSearcher(context, trimmedTerm, resultLimit, includeContainsMatch);
            CacheUsers($"sam:{resultLimit}:{includeContainsMatch}::{trimmedTerm}", results);
            sb.AppendLine($"[2] PrincipalSearcher completed: {totalTimer.ElapsedMilliseconds} ms");
            sb.AppendLine($"[3] Loop processed {results.Count} items: {totalTimer.ElapsedMilliseconds} ms");

            totalTimer.Stop();
            sb.AppendLine($"[TOTAL] {totalTimer.ElapsedMilliseconds} ms ✅ Found: {results.Count}");
            File.AppendAllText(logFile, sb.ToString());
            return results;
        }
        catch (Exception ex)
        {
            sb.AppendLine($"PrincipalSearcher ERROR: {ex.Message}");
            File.AppendAllText(logFile, sb.ToString());
            return results;
        }
    }

    private List<UserInfo> SearchUsersPartialWithPrincipalSearcher(
        PrincipalContext context,
        string searchTerm,
        int resultLimit = 50,
        bool includeContainsMatch = true)
    {
        var results = new List<UserInfo>();

        string trimmedTerm = searchTerm.Trim();

        // Faster path first: indexed-friendly prefix match.
        var prefixFilter = new UserPrincipal(context) { SamAccountName = $"{trimmedTerm}*" };
        AppendPrincipalSearchResults(prefixFilter, results, resultLimit);
        prefixFilter.Dispose();

        // Complete behavior: broaden to contains if needed to fill up to resultLimit.
        if (includeContainsMatch && results.Count < resultLimit)
        {
            var containsFilter = new UserPrincipal(context) { SamAccountName = $"*{trimmedTerm}*" };
            AppendPrincipalSearchResults(containsFilter, results, resultLimit);
            containsFilter.Dispose();
        }

        return results;
    }

    /// <summary>
    /// Load full user details (Enabled, IsAccountLocked, etc.) 
    /// for a user that was found in a search result. Enriches a basic UserInfo object
    /// with additional properties from AD.
    /// NOTE: PasswordExpirationDate is NOT loaded here due to complexity of calculating
    /// with domain password policy. Use GetPasswordExpirationDate() for that if needed.
    /// </summary>
    public UserInfo? LoadFullUserDetails(
        PrincipalContext context,
        UserInfo basicUserInfo)
    {
        if (basicUserInfo is null)
            return null;

        try
        {
            using var userFilter = new UserPrincipal(context)
            {
                SamAccountName = basicUserInfo.SamAccountName
            };

            using var searcher = new PrincipalSearcher(userFilter);
            using var user = searcher.FindOne() as UserPrincipal;

            if (user is null)
                return basicUserInfo; // Return basic info if full lookup fails

            // Enrich with full details
            basicUserInfo.Email = user.EmailAddress ?? string.Empty;
            basicUserInfo.UserPrincipalName = user.UserPrincipalName ?? string.Empty;
            basicUserInfo.FirstName = user.GivenName ?? string.Empty;
            basicUserInfo.LastName = user.Surname ?? string.Empty;
            basicUserInfo.Enabled = user.Enabled ?? false;
            basicUserInfo.IsAccountLocked = user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now;
            basicUserInfo.IsPasswordExpired = IsPasswordExpired(user);
            // NOTE: Not loading PasswordExpirationDate - too complex without domain policy

            return basicUserInfo;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error loading full user details: {ex.Message}");
            return basicUserInfo; // Return basic info on error
        }
    }

    /// <summary>
    /// Search users with fallback: try SAM first, if no results try DisplayName.
    /// This allows searching by first name, last name, or username without losing performance.
    /// </summary>
    public List<UserInfo> SearchUsersWithFallback(
        PrincipalContext context,
        string searchTerm,
        int resultLimit = 50,
        bool includeContainsMatch = true)
    {
        var results = new List<UserInfo>();
        var timer = Stopwatch.StartNew();
        var logFile = Path.GetTempPath();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"\n{'='} SearchUsersWithFallback: {searchTerm} {'='}");

        try
        {
            string trimmedTerm = searchTerm.Trim();
            sb.AppendLine($"[1] Start: 0 ms");

            bool looksLikeExactSam =
                !trimmedTerm.Contains(' ') &&
                !trimmedTerm.Contains('*') &&
                !trimmedTerm.Contains('@') &&
                trimmedTerm.Length >= 6;

            if (looksLikeExactSam)
            {
                using var exactUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, trimmedTerm);
                sb.AppendLine($"[2] Exact FindByIdentity() completed: {timer.ElapsedMilliseconds} ms");

                if (exactUser is not null)
                {
                    var exactResult = new UserInfo
                    {
                        DisplayName = exactUser.DisplayName ?? string.Empty,
                        SamAccountName = exactUser.SamAccountName ?? string.Empty,
                        DistinguishedName = exactUser.DistinguishedName ?? string.Empty,
                        Enabled = exactUser.Enabled ?? false,
                        IsAccountLocked = exactUser.AccountLockoutTime.HasValue && exactUser.AccountLockoutTime.Value > DateTime.Now
                    };

                    results.Add(exactResult);
                    LastSearchUsersWithFallbackLatencyMs = timer.ElapsedMilliseconds;
                    sb.AppendLine($"[3] Exact match found, fast return: {timer.ElapsedMilliseconds} ms");
                    sb.AppendLine($"[TOTAL] {timer.ElapsedMilliseconds} ms ✅");
                    File.AppendAllText(logFile, sb.ToString());
                    return results;
                }
            }

            if (TryGetCachedUsers($"fallback:{resultLimit}:{includeContainsMatch}::{trimmedTerm}", out var cachedResults))
            {
                results.AddRange(cachedResults);
                timer.Stop();
                LastSearchUsersWithFallbackLatencyMs = timer.ElapsedMilliseconds;
                sb.AppendLine("[2] Cache hit ✅");
                sb.AppendLine($"[TOTAL] {timer.ElapsedMilliseconds} ms ✅ Found: {results.Count}");

                if (Interlocked.CompareExchange(ref _firstUserQueryAdPathLogged, 1, 0) == 0)
                {
                    sb.AppendLine(
                        $"[FIRST_USER_QUERY_AD_PATH] UTC={DateTime.UtcNow:O} Query='{trimmedTerm}' LatencyMs={timer.ElapsedMilliseconds} Results={results.Count}");
                }

                File.AppendAllText(logFile, sb.ToString());
                return results;
            }

            // First attempt: Search by SAM account name (most common)
            var samResults = SearchUsersPartial(context, trimmedTerm, resultLimit, includeContainsMatch);
            sb.AppendLine($"[2] SAM search completed: {timer.ElapsedMilliseconds} ms, Found: {samResults.Count}");

            if (samResults.Count > 0)
            {
                // SAM search found results - use them
                results.AddRange(samResults);
                sb.AppendLine($"[3] Using SAM results: {results.Count} users");
            }
            else
            {
                // SAM search found nothing - try DisplayName search (fallback)
                sb.AppendLine($"[3] SAM found nothing, trying DisplayName fallback...");

                var displayNameResults = SearchUsersByDisplayName(context, trimmedTerm, resultLimit);
                sb.AppendLine($"[4] DisplayName search completed: {timer.ElapsedMilliseconds} ms, Found: {displayNameResults.Count}");

                results.AddRange(displayNameResults);
                sb.AppendLine($"[5] Using DisplayName fallback results: {results.Count} users");
            }

            CacheUsers($"fallback:{resultLimit}:{includeContainsMatch}::{trimmedTerm}", results);

            timer.Stop();
            LastSearchUsersWithFallbackLatencyMs = timer.ElapsedMilliseconds;
            sb.AppendLine($"[TOTAL] {timer.ElapsedMilliseconds} ms ✅ Found: {results.Count}");

            if (Interlocked.CompareExchange(ref _firstUserQueryAdPathLogged, 1, 0) == 0)
            {
                sb.AppendLine(
                    $"[FIRST_USER_QUERY_AD_PATH] UTC={DateTime.UtcNow:O} Query='{trimmedTerm}' LatencyMs={timer.ElapsedMilliseconds} Results={results.Count}");
            }

            File.AppendAllText(logFile, sb.ToString());
            return results;
        }
        catch (Exception ex)
        {
            timer.Stop();
            Console.WriteLine(
                $"User search with fallback error: {ex.Message}. Total: {timer.ElapsedMilliseconds} ms");
            throw;
        }
    }

    /// <summary>
    /// Search users by DisplayName (for fallback when SAM search returns nothing).
    /// </summary>
    private List<UserInfo> SearchUsersByDisplayName(
        PrincipalContext context,
        string searchTerm,
        int resultLimit = 50)
    {
        string trimmedTerm = searchTerm.Trim();

        if (TryGetCachedUsers($"display:{resultLimit}::{trimmedTerm}", out var cachedResults))
            return cachedResults;

        var results = SearchUsersByDisplayNameWithPrincipalSearcher(context, trimmedTerm, resultLimit);
        CacheUsers($"display:{resultLimit}::{trimmedTerm}", results);
        return results;
    }

    private bool TryGetCachedUsers(string key, out List<UserInfo> results)
    {
        results = new List<UserInfo>();

        if (!_userSearchCache.TryGetValue(key, out var cacheEntry))
            return false;

        if (DateTimeOffset.UtcNow - cacheEntry.CachedAt > UserSearchCacheTtl)
        {
            _userSearchCache.TryRemove(key, out _);
            return false;
        }

        results = new List<UserInfo>(cacheEntry.Results);
        return true;
    }

    private void CacheUsers(string key, List<UserInfo> results)
    {
        _userSearchCache[key] = (DateTimeOffset.UtcNow, new List<UserInfo>(results));
    }

    private List<UserInfo> SearchUsersByDisplayNameWithPrincipalSearcher(
        PrincipalContext context,
        string searchTerm,
        int resultLimit = 50)
    {
        var results = new List<UserInfo>();
        string trimmedTerm = searchTerm.Trim();

        var prefixFilter = new UserPrincipal(context) { DisplayName = $"{trimmedTerm}*" };
        AppendPrincipalSearchResults(prefixFilter, results, resultLimit);
        prefixFilter.Dispose();

        if (results.Count < resultLimit)
        {
            var containsFilter = new UserPrincipal(context) { DisplayName = $"*{trimmedTerm}*" };
            AppendPrincipalSearchResults(containsFilter, results, resultLimit);
            containsFilter.Dispose();
        }

        return results;
    }

    private static void AppendPrincipalSearchResults(
        UserPrincipal filter,
        List<UserInfo> target,
        int resultLimit)
    {
        using var searcher = new PrincipalSearcher(filter);
        var allMatches = searcher.FindAll();

        foreach (var match in allMatches)
        {
            if (target.Count >= resultLimit)
                break;

            try
            {
                if (match is UserPrincipal user)
                {
                    var sam = user.SamAccountName ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(sam) || target.Any(u =>
                        string.Equals(u.SamAccountName, sam, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    target.Add(new UserInfo
                    {
                        DisplayName = user.DisplayName ?? string.Empty,
                        SamAccountName = sam,
                        DistinguishedName = user.DistinguishedName ?? string.Empty
                    });
                }
            }
            finally
            {
                (match as IDisposable)?.Dispose();
            }
        }
    }

    private static UserInfo? TryMapUser(UserPrincipal? user)
    {
        if (user is null)
            return null;

        var sam = user.SamAccountName ?? string.Empty;
        var distinguishedName = user.DistinguishedName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sam) && string.IsNullOrWhiteSpace(distinguishedName))
            return null;

        return new UserInfo
        {
            DisplayName = user.DisplayName ?? string.Empty,
            SamAccountName = sam,
            DistinguishedName = distinguishedName,
            Enabled = user.Enabled ?? false,
            IsAccountLocked = user.AccountLockoutTime.HasValue && user.AccountLockoutTime.Value > DateTime.Now
        };
    }

    private static ComputerInfo? TryMapComputer(ComputerPrincipal? computer)
    {
        if (computer is null)
            return null;

        var sam = computer.SamAccountName ?? string.Empty;
        var distinguishedName = computer.DistinguishedName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sam) && string.IsNullOrWhiteSpace(distinguishedName))
            return null;

        return new ComputerInfo
        {
            DisplayName = computer.Name ?? string.Empty,
            SamAccountName = sam,
            DistinguishedName = distinguishedName
        };
    }

    private static GroupInfo? TryMapGroup(GroupPrincipal? group)
    {
        if (group is null)
            return null;

        var sam = group.SamAccountName ?? string.Empty;
        var distinguishedName = group.DistinguishedName ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sam) && string.IsNullOrWhiteSpace(distinguishedName))
            return null;

        return new GroupInfo
        {
            DisplayName = group.Name ?? string.Empty,
            SamAccountName = sam,
            DistinguishedName = distinguishedName
        };
    }

    private static string? BuildIdentityKey(string? samAccountName, string? distinguishedName)
    {
        if (!string.IsNullOrWhiteSpace(samAccountName))
            return $"SAM:{samAccountName}";

        if (!string.IsNullOrWhiteSpace(distinguishedName))
            return $"DN:{distinguishedName}";

        return null;
    }

    private static void InvokeTerminalSignalSafe(
        Action<ProgressiveSearchSignal>? onTerminalSignal,
        ProgressiveSearchSignal signal)
    {
        if (onTerminalSignal is null)
            return;

        try
        {
            onTerminalSignal(signal);
        }
        catch (Exception callbackEx)
        {
            WriteProgressiveSearchDiagnostic(signal.SearchKind.ToUpperInvariant(), signal.Query, "TerminalSignalCallbackFailed", signal.ElapsedMs, signal.ProducedCount, callbackEx.GetType().Name);
        }
    }

    private static void WriteProgressiveSearchDiagnostic(
        string searchKind,
        string query,
        string phase,
        long elapsedMs,
        int producedCount,
        string details = "")
    {
        try
        {
            var logFile = Path.Combine(Path.GetTempPath(), "ADToolbox_Timing.txt");
            var suffix = string.IsNullOrWhiteSpace(details) ? string.Empty : $" {details}";
            File.AppendAllText(
                logFile,
                $"[PROGRESSIVE_{searchKind}] UTC={DateTime.UtcNow:O} Query='{query}' Phase={phase} ElapsedMs={elapsedMs} Produced={producedCount}{suffix}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never impact search execution.
        }
    }

    private static bool IsAdConnectionOrAuthFailure(Exception ex)
    {
        var message = ex.Message ?? string.Empty;
        return ex is PrincipalServerDownException ||
               ex is UnauthorizedAccessException ||
               message.IndexOf("The server is not operational", StringComparison.OrdinalIgnoreCase) >= 0 ||
               message.IndexOf("The user name or password is incorrect", StringComparison.OrdinalIgnoreCase) >= 0 ||
               message.IndexOf("Logon failure", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static async IAsyncEnumerable<T> EnumerateChannel<T>(
        ChannelReader<T> reader,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in reader.ReadAllAsync(cancellationToken))
        {
            yield return item;
        }
    }

    public async IAsyncEnumerable<UserInfo> StreamUsersWithFallbackAsync(
        PrincipalContext context,
        string searchTerm,
        int resultLimit,
        bool includeContainsMatch,
        Action<ProgressiveSearchSignal>? onTerminalSignal,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<UserInfo>(new BoundedChannelOptions(128)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });

        var producerTask = Task.Run(() =>
        {
            var trimmedTerm = searchTerm.Trim();
            var timer = Stopwatch.StartNew();
            var produced = 0;
            var publishedIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var terminalSignaled = false;
            var rmojaBenchmarkOccurrence = 0;

            if (string.Equals(trimmedTerm, "rmoja", StringComparison.OrdinalIgnoreCase))
            {
                rmojaBenchmarkOccurrence = Interlocked.Increment(ref _rmojaUsersBenchmarkCount);
                if (rmojaBenchmarkOccurrence <= 2)
                {
                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "BENCHMARK_RMOJA_SEARCH_BEGIN", timer.ElapsedMilliseconds, produced, $"Occurrence={rmojaBenchmarkOccurrence}");
                }
            }

            void SignalTerminal(ProgressiveSearchSignal signal)
            {
                if (terminalSignaled)
                    return;

                terminalSignaled = true;
                InvokeTerminalSignalSafe(onTerminalSignal, signal);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "Start", timer.ElapsedMilliseconds, produced);

                bool looksLikeExactSam =
                    !trimmedTerm.Contains(' ') &&
                    !trimmedTerm.Contains('*') &&
                    !trimmedTerm.Contains('@') &&
                    trimmedTerm.Length >= 6;

                if (looksLikeExactSam)
                {
                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "ExactFindByIdentityBegin", timer.ElapsedMilliseconds, produced);
                    using var exactUser = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, trimmedTerm);
                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "ExactFindByIdentityEnd", timer.ElapsedMilliseconds, produced);

                    cancellationToken.ThrowIfCancellationRequested();

                    var mappedExact = TryMapUser(exactUser);
                    var identityKey = mappedExact is null ? null : BuildIdentityKey(mappedExact.SamAccountName, mappedExact.DistinguishedName);
                    if (mappedExact is not null && identityKey is not null && publishedIdentities.Add(identityKey))
                    {
                        channel.Writer.WriteAsync(mappedExact, cancellationToken).AsTask().GetAwaiter().GetResult();
                        produced++;
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);

                        SignalTerminal(new ProgressiveSearchSignal(
                            "Users",
                            trimmedTerm,
                            ProgressiveSearchTerminalStatus.Completed,
                            produced,
                            timer.ElapsedMilliseconds,
                            "Exact match completed."));

                        channel.Writer.TryComplete();
                        return;
                    }
                }

                Exception? primaryFailure = null;
                WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "SamFindAllBegin", timer.ElapsedMilliseconds, produced);
                try
                {
                    if (UseDirectorySearcherForSamPrefixExperiment)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var escapedTerm = EscapeLdapFilter(trimmedTerm);
                        var ldapPrefixFilter = $"(&(objectCategory=person)(objectClass=user)(sAMAccountName={escapedTerm}*))";

                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_BEGIN", timer.ElapsedMilliseconds, produced, $"Pattern=prefix Filter={ldapPrefixFilter}");

                        try
                        {
                            using var searchRoot = CreateDirectorySearchRoot(context);
                            var searchRootDn = string.Empty;
                            try
                            {
                                searchRootDn = searchRoot.Properties["distinguishedName"]?.Value?.ToString() ?? string.Empty;
                            }
                            catch
                            {
                                searchRootDn = string.Empty;
                            }

                            var rootDetails = string.IsNullOrWhiteSpace(searchRootDn)
                                ? $"RootPath={searchRoot.Path} RootDN=<empty>"
                                : $"RootPath={searchRoot.Path} RootDN={searchRootDn}";
                            WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_SEARCH_ROOT", timer.ElapsedMilliseconds, produced, rootDetails);

                            using var searcher = new DirectorySearcher(searchRoot)
                            {
                                Filter = ldapPrefixFilter,
                                SearchScope = SearchScope.Subtree,
                                SizeLimit = Math.Min(resultLimit, 50)
                            };

                            searcher.PropertiesToLoad.Add("sAMAccountName");
                            searcher.PropertiesToLoad.Add("distinguishedName");
                            searcher.PropertiesToLoad.Add("displayName");
                            searcher.PropertiesToLoad.Add("userAccountControl");
                            searcher.PropertiesToLoad.Add("lockoutTime");

                            using var prefixMatches = searcher.FindAll();
                            WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_FINDALL_RETURNED", timer.ElapsedMilliseconds, produced, $"Pattern=prefix ReturnedCount={prefixMatches.Count}");
                            if (rmojaBenchmarkOccurrence is 1 or 2)
                            {
                                WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "BENCHMARK_RMOJA_FINDALL_RETURNED", timer.ElapsedMilliseconds, produced, $"Occurrence={rmojaBenchmarkOccurrence} ReturnedCount={prefixMatches.Count}");
                            }

                            var firstMappedLogged = false;
                            var firstPublishedLogged = false;

                            foreach (SearchResult match in prefixMatches)
                            {
                                cancellationToken.ThrowIfCancellationRequested();

                                if (produced >= resultLimit)
                                    break;

                                var mapped = TryMapUser(match);
                                var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                                if (mapped is null || itemIdentityKey is null || !publishedIdentities.Add(itemIdentityKey))
                                    continue;

                                if (!firstMappedLogged)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_FIRST_RESULT_MAPPED", timer.ElapsedMilliseconds, produced, "Pattern=prefix");
                                    if (rmojaBenchmarkOccurrence is 1 or 2)
                                    {
                                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "BENCHMARK_RMOJA_FIRST_RESULT_MAPPED", timer.ElapsedMilliseconds, produced, $"Occurrence={rmojaBenchmarkOccurrence}");
                                    }
                                    firstMappedLogged = true;
                                }

                                cancellationToken.ThrowIfCancellationRequested();
                                channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                                produced++;

                                if (!firstPublishedLogged)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_FIRST_RESULT_PUBLISHED", timer.ElapsedMilliseconds, produced, "Pattern=prefix");
                                    firstPublishedLogged = true;
                                }

                                if (produced == 1)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                                }
                            }

                            WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_COMPLETED", timer.ElapsedMilliseconds, produced, "Pattern=prefix");
                        }
                        catch (Exception ldapEx)
                        {
                            WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "LDAP_PREFIX_FAILED", timer.ElapsedMilliseconds, produced, $"Pattern=prefix {ldapEx.GetType().Name} Message={ldapEx.Message}");
                            throw;
                        }
                    }
                    else
                    {
                        using var prefixFilter = new UserPrincipal(context) { SamAccountName = $"{trimmedTerm}*" };
                        using var prefixSearcher = new PrincipalSearcher(prefixFilter);
                        var allPrefixMatches = prefixSearcher.FindAll();
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "SamFindAllReturned", timer.ElapsedMilliseconds, produced, "Pattern=prefix");

                        foreach (var match in allPrefixMatches)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            try
                            {
                                if (produced >= resultLimit)
                                    break;

                                var mapped = TryMapUser(match as UserPrincipal);
                                var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                                if (mapped is null || itemIdentityKey is null || !publishedIdentities.Add(itemIdentityKey))
                                    continue;

                                channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                                produced++;
                                if (produced == 1)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                                }
                            }
                            finally
                            {
                                (match as IDisposable)?.Dispose();
                            }
                        }
                    }

                    if (includeContainsMatch && produced < resultLimit)
                    {
                        using var containsFilter = new UserPrincipal(context) { SamAccountName = $"*{trimmedTerm}*" };
                        using var containsSearcher = new PrincipalSearcher(containsFilter);
                        var allContainsMatches = containsSearcher.FindAll();
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "SamFindAllReturned", timer.ElapsedMilliseconds, produced, "Pattern=contains");

                        foreach (var match in allContainsMatches)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            try
                            {
                                if (produced >= resultLimit)
                                    break;

                                var mapped = TryMapUser(match as UserPrincipal);
                                var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                                if (mapped is null || itemIdentityKey is null || !publishedIdentities.Add(itemIdentityKey))
                                    continue;

                                channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                                produced++;
                                if (produced == 1)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                                }
                            }
                            finally
                            {
                                (match as IDisposable)?.Dispose();
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    primaryFailure = ex;
                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "PrimarySearchFailure", timer.ElapsedMilliseconds, produced, ex.GetType().Name);
                }

                if (produced == 0)
                {
                    bool fallbackSucceeded = false;
                    try
                    {
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "DisplayFallbackBegin", timer.ElapsedMilliseconds, produced);
                        using var prefixDisplayFilter = new UserPrincipal(context) { DisplayName = $"{trimmedTerm}*" };
                        using var prefixDisplaySearcher = new PrincipalSearcher(prefixDisplayFilter);
                        var displayPrefixMatches = prefixDisplaySearcher.FindAll();
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "DisplayFallbackFindAllReturned", timer.ElapsedMilliseconds, produced, "Pattern=prefix");

                        foreach (var match in displayPrefixMatches)
                        {
                            cancellationToken.ThrowIfCancellationRequested();

                            try
                            {
                                if (produced >= resultLimit)
                                    break;

                                var mapped = TryMapUser(match as UserPrincipal);
                                var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                                if (mapped is null || itemIdentityKey is null || !publishedIdentities.Add(itemIdentityKey))
                                    continue;

                                channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                                produced++;
                                fallbackSucceeded = true;
                                if (produced == 1)
                                {
                                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                                }
                            }
                            finally
                            {
                                (match as IDisposable)?.Dispose();
                            }
                        }

                        if (includeContainsMatch && produced < resultLimit)
                        {
                            using var containsDisplayFilter = new UserPrincipal(context) { DisplayName = $"*{trimmedTerm}*" };
                            using var containsDisplaySearcher = new PrincipalSearcher(containsDisplayFilter);
                            var displayContainsMatches = containsDisplaySearcher.FindAll();
                            WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "DisplayFallbackFindAllReturned", timer.ElapsedMilliseconds, produced, "Pattern=contains");

                            foreach (var match in displayContainsMatches)
                            {
                                cancellationToken.ThrowIfCancellationRequested();

                                try
                                {
                                    if (produced >= resultLimit)
                                        break;

                                    var mapped = TryMapUser(match as UserPrincipal);
                                    var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                                    if (mapped is null || itemIdentityKey is null || !publishedIdentities.Add(itemIdentityKey))
                                        continue;

                                    channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                                    produced++;
                                    fallbackSucceeded = true;
                                    if (produced == 1)
                                    {
                                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                                    }
                                }
                                finally
                                {
                                    (match as IDisposable)?.Dispose();
                                }
                            }
                        }
                    }
                    catch (Exception fallbackEx)
                    {
                        if (primaryFailure is not null)
                        {
                            SignalTerminal(new ProgressiveSearchSignal(
                                "Users",
                                trimmedTerm,
                                ProgressiveSearchTerminalStatus.CompleteFailure,
                                produced,
                                timer.ElapsedMilliseconds,
                                $"Primary and fallback failed: {primaryFailure.Message} | {fallbackEx.Message}"));
                            channel.Writer.TryComplete(new AggregateException(primaryFailure, fallbackEx));
                            return;
                        }

                        var status = IsAdConnectionOrAuthFailure(fallbackEx)
                            ? ProgressiveSearchTerminalStatus.AdConnectionOrAuthenticationFailure
                            : ProgressiveSearchTerminalStatus.CompleteFailure;

                        SignalTerminal(new ProgressiveSearchSignal(
                            "Users",
                            trimmedTerm,
                            status,
                            produced,
                            timer.ElapsedMilliseconds,
                            fallbackEx.Message));
                        channel.Writer.TryComplete(fallbackEx);
                        return;
                    }

                    if (primaryFailure is not null && fallbackSucceeded)
                    {
                        SignalTerminal(new ProgressiveSearchSignal(
                            "Users",
                            trimmedTerm,
                            ProgressiveSearchTerminalStatus.PrimarySearchFailureFallbackSucceeded,
                            produced,
                            timer.ElapsedMilliseconds,
                            primaryFailure.Message));
                        WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "EnumerationCompleted", timer.ElapsedMilliseconds, produced, "PrimaryFailedFallbackSucceeded");
                        channel.Writer.TryComplete();
                        return;
                    }
                }
                else if (primaryFailure is not null)
                {
                    SignalTerminal(new ProgressiveSearchSignal(
                        "Users",
                        trimmedTerm,
                        ProgressiveSearchTerminalStatus.PartialFailureAfterResults,
                        produced,
                        timer.ElapsedMilliseconds,
                        primaryFailure.Message));
                    WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "EnumerationCompleted", timer.ElapsedMilliseconds, produced, "PartialFailureAfterResults");
                    channel.Writer.TryComplete();
                    return;
                }

                SignalTerminal(new ProgressiveSearchSignal(
                    "Users",
                    trimmedTerm,
                    ProgressiveSearchTerminalStatus.Completed,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search completed."));
                WriteProgressiveSearchDiagnostic("USERS", trimmedTerm, "EnumerationCompleted", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (OperationCanceledException)
            {
                SignalTerminal(new ProgressiveSearchSignal(
                    "Users",
                    searchTerm.Trim(),
                    ProgressiveSearchTerminalStatus.Canceled,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search canceled."));
                WriteProgressiveSearchDiagnostic("USERS", searchTerm.Trim(), "Canceled", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                var status = IsAdConnectionOrAuthFailure(ex)
                    ? ProgressiveSearchTerminalStatus.AdConnectionOrAuthenticationFailure
                    : ProgressiveSearchTerminalStatus.CompleteFailure;

                SignalTerminal(new ProgressiveSearchSignal(
                    "Users",
                    searchTerm.Trim(),
                    status,
                    produced,
                    timer.ElapsedMilliseconds,
                    ex.Message));
                WriteProgressiveSearchDiagnostic("USERS", searchTerm.Trim(), "Failed", timer.ElapsedMilliseconds, produced, ex.GetType().Name);
                channel.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var item in EnumerateChannel(channel.Reader, cancellationToken))
                yield return item;
        }
        finally
        {
            await producerTask.ConfigureAwait(false);
        }
    }

    public async IAsyncEnumerable<ComputerInfo> StreamComputersPartialAsync(
        PrincipalContext context,
        string searchTerm,
        int resultLimit,
        Action<ProgressiveSearchSignal>? onTerminalSignal,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<ComputerInfo>(new BoundedChannelOptions(128)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });

        var producerTask = Task.Run(() =>
        {
            var trimmedTerm = searchTerm.Trim();
            var timer = Stopwatch.StartNew();
            var produced = 0;
            var seenIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var terminalSignaled = false;

            void SignalTerminal(ProgressiveSearchSignal signal)
            {
                if (terminalSignaled)
                    return;

                terminalSignaled = true;
                InvokeTerminalSignalSafe(onTerminalSignal, signal);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteProgressiveSearchDiagnostic("COMPUTERS", trimmedTerm, "Start", timer.ElapsedMilliseconds, produced);

                void SearchBySamPattern(string samPattern)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    WriteProgressiveSearchDiagnostic("COMPUTERS", trimmedTerm, "FindAllBegin", timer.ElapsedMilliseconds, produced, $"Pattern={samPattern}");

                    using var computerFilter = new ComputerPrincipal(context);
                    computerFilter.SamAccountName = samPattern;

                    using var searcher = new PrincipalSearcher(computerFilter);
                    var allMatches = searcher.FindAll();

                    WriteProgressiveSearchDiagnostic("COMPUTERS", trimmedTerm, "FindAllReturned", timer.ElapsedMilliseconds, produced, $"Pattern={samPattern}");

                    foreach (var match in allMatches)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        try
                        {
                            if (produced >= resultLimit)
                                break;

                            var mapped = TryMapComputer(match as ComputerPrincipal);
                            var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                            if (mapped is null || itemIdentityKey is null || !seenIdentities.Add(itemIdentityKey))
                                continue;

                            channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                            produced++;
                            if (produced == 1)
                                WriteProgressiveSearchDiagnostic("COMPUTERS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                        }
                        finally
                        {
                            (match as IDisposable)?.Dispose();
                        }
                    }
                }

                SearchBySamPattern($"{trimmedTerm}*");
                if (produced == 0)
                    SearchBySamPattern($"*{trimmedTerm}*");

                SignalTerminal(new ProgressiveSearchSignal(
                    "Computers",
                    trimmedTerm,
                    ProgressiveSearchTerminalStatus.Completed,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search completed."));

                WriteProgressiveSearchDiagnostic("COMPUTERS", trimmedTerm, "EnumerationCompleted", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (OperationCanceledException)
            {
                SignalTerminal(new ProgressiveSearchSignal(
                    "Computers",
                    searchTerm.Trim(),
                    ProgressiveSearchTerminalStatus.Canceled,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search canceled."));
                WriteProgressiveSearchDiagnostic("COMPUTERS", searchTerm.Trim(), "Canceled", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                var status = IsAdConnectionOrAuthFailure(ex)
                    ? ProgressiveSearchTerminalStatus.AdConnectionOrAuthenticationFailure
                    : (produced > 0 ? ProgressiveSearchTerminalStatus.PartialFailureAfterResults : ProgressiveSearchTerminalStatus.CompleteFailure);

                SignalTerminal(new ProgressiveSearchSignal(
                    "Computers",
                    searchTerm.Trim(),
                    status,
                    produced,
                    timer.ElapsedMilliseconds,
                    ex.Message));
                WriteProgressiveSearchDiagnostic("COMPUTERS", searchTerm.Trim(), "Failed", timer.ElapsedMilliseconds, produced, ex.GetType().Name);
                channel.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var item in EnumerateChannel(channel.Reader, cancellationToken))
                yield return item;
        }
        finally
        {
            await producerTask.ConfigureAwait(false);
        }
    }

    public async IAsyncEnumerable<GroupInfo> StreamGroupsPartialAsync(
        PrincipalContext context,
        string searchTerm,
        int resultLimit,
        Action<ProgressiveSearchSignal>? onTerminalSignal,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var channel = Channel.CreateBounded<GroupInfo>(new BoundedChannelOptions(128)
        {
            SingleReader = true,
            SingleWriter = true,
            FullMode = BoundedChannelFullMode.Wait
        });

        var producerTask = Task.Run(() =>
        {
            var trimmedTerm = searchTerm.Trim();
            var timer = Stopwatch.StartNew();
            var produced = 0;
            var seenIdentities = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var terminalSignaled = false;

            void SignalTerminal(ProgressiveSearchSignal signal)
            {
                if (terminalSignaled)
                    return;

                terminalSignaled = true;
                InvokeTerminalSignalSafe(onTerminalSignal, signal);
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                WriteProgressiveSearchDiagnostic("GROUPS", trimmedTerm, "Start", timer.ElapsedMilliseconds, produced);

                void SearchBySamPattern(string samPattern)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    WriteProgressiveSearchDiagnostic("GROUPS", trimmedTerm, "FindAllBegin", timer.ElapsedMilliseconds, produced, $"Pattern={samPattern}");

                    using var groupFilter = new GroupPrincipal(context);
                    groupFilter.SamAccountName = samPattern;

                    using var searcher = new PrincipalSearcher(groupFilter);
                    var allMatches = searcher.FindAll();

                    WriteProgressiveSearchDiagnostic("GROUPS", trimmedTerm, "FindAllReturned", timer.ElapsedMilliseconds, produced, $"Pattern={samPattern}");

                    foreach (var match in allMatches)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        try
                        {
                            if (produced >= resultLimit)
                                break;

                            var mapped = TryMapGroup(match as GroupPrincipal);
                            var itemIdentityKey = mapped is null ? null : BuildIdentityKey(mapped.SamAccountName, mapped.DistinguishedName);
                            if (mapped is null || itemIdentityKey is null || !seenIdentities.Add(itemIdentityKey))
                                continue;

                            channel.Writer.WriteAsync(mapped, cancellationToken).AsTask().GetAwaiter().GetResult();
                            produced++;
                            if (produced == 1)
                                WriteProgressiveSearchDiagnostic("GROUPS", trimmedTerm, "FirstResultProduced", timer.ElapsedMilliseconds, produced);
                        }
                        finally
                        {
                            (match as IDisposable)?.Dispose();
                        }
                    }
                }

                SearchBySamPattern($"{trimmedTerm}*");
                if (produced < resultLimit)
                    SearchBySamPattern($"*{trimmedTerm}*");

                SignalTerminal(new ProgressiveSearchSignal(
                    "Groups",
                    trimmedTerm,
                    ProgressiveSearchTerminalStatus.Completed,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search completed."));

                WriteProgressiveSearchDiagnostic("GROUPS", trimmedTerm, "EnumerationCompleted", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (OperationCanceledException)
            {
                SignalTerminal(new ProgressiveSearchSignal(
                    "Groups",
                    searchTerm.Trim(),
                    ProgressiveSearchTerminalStatus.Canceled,
                    produced,
                    timer.ElapsedMilliseconds,
                    "Search canceled."));
                WriteProgressiveSearchDiagnostic("GROUPS", searchTerm.Trim(), "Canceled", timer.ElapsedMilliseconds, produced);
                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                var status = IsAdConnectionOrAuthFailure(ex)
                    ? ProgressiveSearchTerminalStatus.AdConnectionOrAuthenticationFailure
                    : (produced > 0 ? ProgressiveSearchTerminalStatus.PartialFailureAfterResults : ProgressiveSearchTerminalStatus.CompleteFailure);

                SignalTerminal(new ProgressiveSearchSignal(
                    "Groups",
                    searchTerm.Trim(),
                    status,
                    produced,
                    timer.ElapsedMilliseconds,
                    ex.Message));
                WriteProgressiveSearchDiagnostic("GROUPS", searchTerm.Trim(), "Failed", timer.ElapsedMilliseconds, produced, ex.GetType().Name);
                channel.Writer.TryComplete(ex);
            }
        }, CancellationToken.None);

        try
        {
            await foreach (var item in EnumerateChannel(channel.Reader, cancellationToken))
                yield return item;
        }
        finally
        {
            await producerTask.ConfigureAwait(false);
        }
    }

    public Dictionary<string, object?> GetUserAllAttributes(
        PrincipalContext context,
        string samAccountName)
    {
        var attributes = new Dictionary<string, object?>();

        try
        {
            // Find the user using authenticated PrincipalContext
            UserPrincipal? user = null;
            using (var filter = new UserPrincipal(context) { SamAccountName = samAccountName })
            using (var searcher = new PrincipalSearcher(filter))
            {
                user = searcher.FindOne() as UserPrincipal;
            }

            if (user == null)
            {
                attributes["Error"] = $"User not found: {samAccountName}";
                return attributes;
            }

            // Properties to exclude (system/technical properties not useful for display)
            var excludeProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Context", "ContextType", "AdvancedSearchFilter", "AllowReversiblePasswordEncryption",
                "BadLogonCount", "Certificates", "DelegationPermitted", "Guid", "PermittedWorkstations",
                "SamAccountName", "Sid", "SmartcardLogonRequired", "StructuralObjectClass",
                "UserCannotChangePassword", "UserPrincipalName", "PasswordExpirationWindow",
                "PasswordNotRequiredForLogon", "Principal", "GetUnderlyingObjectType"
            };

            // Extract properties from UserPrincipal object using reflection
            var userProps = typeof(UserPrincipal).GetProperties(
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

            foreach (var prop in userProps)
            {
                try
                {
                    if (prop.CanRead && !excludeProps.Contains(prop.Name))
                    {
                        var value = prop.GetValue(user);
                        if (value != null)
                        {
                            var strValue = value.ToString();
                            if (!string.IsNullOrEmpty(strValue) && !strValue.StartsWith("System."))
                            {
                                attributes[prop.Name] = strValue;
                            }
                        }
                    }
                }
                catch
                {
                    // Skip properties that can't be read
                }
            }

            // For additional LDAP properties, try DirectoryEntry with explicit LDAP binding
            if (user.DistinguishedName != null)
            {
                try
                {
                    // LDAP properties to exclude
                    var excludeLdapProps = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    {
                        "adspath", "objectClass", "objectSid", "objectGUID", "objectCategory", 
                        "ntPwdHistory", "lmPwdHistory", "supplementalCredentials", "nTSecurityDescriptor",
                        "cn", "distinguishedName", "sAMAccountName", "userPrincipalName",
                        "msDS-User-Account-Control-Computed", "msDS-ResultantPSO", "msDS-PrincipalName",
                        "lastKnownParent", "modifyTimeStamp", "createTimeStamp", "whenCreated", "whenChanged"
                    };

                    string ldapPath = $"LDAP://{context.ConnectedServer}/{user.DistinguishedName}";
                    using (var entry = new System.DirectoryServices.DirectoryEntry(ldapPath))
                    {
                        entry.RefreshCache();
                        
                        foreach (var propName in entry.Properties.PropertyNames)
                        {
                            string propNameStr = (string)propName;
                            if (!attributes.ContainsKey(propNameStr) && !excludeLdapProps.Contains(propNameStr))
                            {
                                var values = entry.Properties[propNameStr];
                                if (values.Count > 0)
                                {
                                    if (values.Count == 1)
                                    {
                                        var val = values[0];
                                        if (val is byte[] bytes)
                                        {
                                            attributes[propNameStr] = BitConverter.ToString(bytes).Replace("-", "");
                                        }
                                        else if (propNameStr == "accountExpires" || propNameStr == "pwdLastSet" ||
                                                 propNameStr == "lastLogon" || propNameStr == "lastLogonTimestamp")
                                        {
                                            if (long.TryParse(val.ToString(), out long ts) && ts > 0 && ts != long.MaxValue)
                                            {
                                                try
                                                {
                                                    attributes[propNameStr] = DateTime.FromFileTime(ts).ToString("yyyy-MM-dd HH:mm:ss");
                                                }
                                                catch
                                                {
                                                    attributes[propNameStr] = val;
                                                }
                                            }
                                            else
                                            {
                                                attributes[propNameStr] = "(never)";
                                            }
                                        }
                                        else if (propNameStr == "userAccountControl")
                                        {
                                            if (int.TryParse(val.ToString(), out int uac))
                                                attributes[propNameStr] = $"{uac} ({FormatUAC(uac)})";
                                            else
                                                attributes[propNameStr] = val;
                                        }
                                        else
                                        {
                                            attributes[propNameStr] = val;
                                        }
                                    }
                                    else
                                    {
                                        attributes[propNameStr] = string.Join("; ", values.Cast<object>());
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Could not get LDAP properties: {ex.Message}");
                    // This is non-fatal - we already have UserPrincipal properties
                }
            }

            user?.Dispose();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting user attributes: {ex.Message}");
            attributes["Error"] = ex.Message;
        }

        return attributes;
    }

    private string FormatUAC(int uac)
    {
        var flags = new List<string>();
        if ((uac & 0x0001) != 0) flags.Add("SCRIPT");
        if ((uac & 0x0002) != 0) flags.Add("ACCOUNTDISABLE");
        if ((uac & 0x0008) != 0) flags.Add("HOMEDIR_REQUIRED");
        if ((uac & 0x0010) != 0) flags.Add("LOCKOUT");
        if ((uac & 0x0020) != 0) flags.Add("PASSWD_NOTREQD");
        if ((uac & 0x0040) != 0) flags.Add("PASSWD_CANT_CHANGE");
        if ((uac & 0x0080) != 0) flags.Add("ENCRYPTED_TEXT_PWD_ALLOWED");
        if ((uac & 0x0100) != 0) flags.Add("TEMP_DUPLICATE_ACCOUNT");
        if ((uac & 0x0200) != 0) flags.Add("NORMAL_ACCOUNT");
        if ((uac & 0x0800) != 0) flags.Add("INTERDOMAIN_TRUST_ACCOUNT");
        if ((uac & 0x1000) != 0) flags.Add("WORKSTATION_TRUST_ACCOUNT");
        if ((uac & 0x2000) != 0) flags.Add("SERVER_TRUST_ACCOUNT");
        if ((uac & 0x10000) != 0) flags.Add("DONT_EXPIRE_PASSWD");
        if ((uac & 0x20000) != 0) flags.Add("MNS_LOGON_ACCOUNT");
        if ((uac & 0x40000) != 0) flags.Add("SMARTCARD_REQUIRED");
        if ((uac & 0x80000) != 0) flags.Add("TRUSTED_FOR_DELEGATION");
        if ((uac & 0x100000) != 0) flags.Add("NOT_DELEGATED");
        if ((uac & 0x200000) != 0) flags.Add("USE_DES_KEY_ONLY");
        if ((uac & 0x400000) != 0) flags.Add("DONT_REQ_PREAUTH");
        if ((uac & 0x800000) != 0) flags.Add("PASSWORD_EXPIRED");
        if ((uac & 0x1000000) != 0) flags.Add("TRUSTED_TO_AUTH_FOR_DELEGATION");
        if ((uac & 0x04000000) != 0) flags.Add("PARTIAL_SECRETS_ACCOUNT");
        return string.Join(", ", flags.Any() ? flags : new List<string> { "NORMAL" });
    }

    private bool IsPasswordExpired(UserPrincipal user)
    {
        try
        {
            // Check if PASSWORD_EXPIRED flag (0x800000) is set in UserAccountControl
            if (user.GetUnderlyingObject() is DirectoryEntry entry)
            {
                if (entry.Properties["userAccountControl"].Value is int uac)
                {
                    // PASSWORD_EXPIRED flag = 0x800000
                    return (uac & 0x800000) != 0;
                }
            }
        }
        catch
        {
            // If we can't determine, assume not expired
        }

        return false;
    }

    /// <summary>
    /// Get password expiration date for a user (deferred calculation for performance)
    /// Call this asynchronously after loading user to get detailed password expiration info
    /// </summary>
    public DateTime? GetPasswordExpirationDate(
        PrincipalContext context,
        string samAccountName)
    {
        try
        {
            using var user = UserPrincipal.FindByIdentity(context, IdentityType.SamAccountName, samAccountName);
            if (user is null)
                return null;

            return CalculatePasswordExpirationDate(user, context);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error getting password expiration date: {ex.Message}");
            return null;
        }
    }

    private DateTime? CalculatePasswordExpirationDate(UserPrincipal user, PrincipalContext? context = null)
    {
        string logPath = Path.Combine(Path.GetTempPath(), "ADToolbox_PasswordDebug.log");
        try
        {
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] CalculatePasswordExpirationDate starting...\n");
            
            if (user.GetUnderlyingObject() is not DirectoryEntry entry)
            {
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] ERROR: GetUnderlyingObject returned null or not DirectoryEntry\n");
                return null;
            }

            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] DirectoryEntry obtained, path: {entry.Path}\n");

            // Use DirectorySearcher to query pwdLastSet directly via LDAP
            using (var searcher = new DirectorySearcher(entry.Parent))
            {
                var dn = entry.Properties["distinguishedName"][0].ToString();
                searcher.Filter = $"(distinguishedName={dn})";
                searcher.PropertiesToLoad.Add("pwdLastSet");
                
                var result = searcher.FindOne();
                if (result == null)
                {
                    File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] ERROR: DirectorySearcher found no result\n");
                    return null;
                }

                var pwdLastSetValues = result.Properties["pwdLastSet"];
                if (pwdLastSetValues == null || pwdLastSetValues.Count == 0)
                {
                    File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] ERROR: pwdLastSet not found in search result\n");
                    return null;
                }

                object? pwdLastSetObj = pwdLastSetValues[0];
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] pwdLastSetObj type = {pwdLastSetObj?.GetType().FullName}, value = {pwdLastSetObj}\n");

                if (!long.TryParse(pwdLastSetObj.ToString(), out long pwdLastSetTicks))
                {
                    File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] ERROR: Failed to parse pwdLastSet\n");
                    return null;
                }

                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] Parsed ticks: {pwdLastSetTicks}\n");

                if (pwdLastSetTicks == 0)
                {
                    File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] pwdLastSetTicks is 0, password never set\n");
                    return null;
                }

                var pwdLastSetDate = DateTime.FromFileTime(pwdLastSetTicks);
                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] Password last set: {pwdLastSetDate}\n");

                return pwdLastSetDate.AddDays(90);
            }
        }
        catch (Exception ex)
        {
            File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] EXCEPTION: {ex.Message}\n{ex.StackTrace}\n");
            return null;
        }
    }

   // ============ COMPUTER SEARCH METHODS ============

    public ComputerInfo? SearchComputer(
        PrincipalContext context,
        string searchTerm)
    {
        var totalTimer = Stopwatch.StartNew();

        try
        {
            ComputerPrincipal? foundComputer = null;
            string trimmedTerm = searchTerm.Trim();

            // Strategy 1: Try exact SAM match
            using (var computerFilter = new ComputerPrincipal(context))
            {
                computerFilter.SamAccountName = trimmedTerm;

                using var searcher = new PrincipalSearcher(computerFilter);
                foundComputer = searcher.FindOne() as ComputerPrincipal;

                Console.WriteLine(
                    $"Computer SAM search (exact): {totalTimer.ElapsedMilliseconds} ms");
            }

            // Strategy 2: Try SAM wildcard
            if (foundComputer is null)
            {
                using (var computerFilter = new ComputerPrincipal(context))
                {
                    computerFilter.SamAccountName = $"*{trimmedTerm}*";

                    using var searcher = new PrincipalSearcher(computerFilter);
                    foundComputer = searcher.FindOne() as ComputerPrincipal;

                    Console.WriteLine(
                        $"Computer SAM search (wildcard): {totalTimer.ElapsedMilliseconds} ms");
                }
            }

            if (foundComputer is null)
            {
                totalTimer.Stop();
                Console.WriteLine(
                    $"Computer not found. Total: {totalTimer.ElapsedMilliseconds} ms");
                return null;
            }

            var result = new ComputerInfo
            {
                DisplayName = foundComputer.Name ?? string.Empty,
                SamAccountName = foundComputer.SamAccountName ?? string.Empty,
                DistinguishedName = foundComputer.DistinguishedName ?? string.Empty,
                Enabled = foundComputer.Enabled ?? false
            };

            // Get additional properties from the authenticated DirectoryEntry
            try
            {
                var entry = foundComputer.GetUnderlyingObject() as DirectoryEntry;
                if (entry != null)
                {
                    // Refresh cache with properties we need
                    entry.RefreshCache(new[]
                    {
                        "operatingSystem",
                        "dNSHostName",
                        "whenCreated",
                        "memberOf",
                        "ms-Mcs-AdmPwd",
                        "primaryGroupID",
                        "lastLogonTimestamp",
                        "lastLogon",
                        "badPasswordTime"
                    });
                    
                    result.OperatingSystem = entry.Properties["operatingSystem"].Value?.ToString() ?? string.Empty;
                    result.DNSHostName = entry.Properties["dNSHostName"].Value?.ToString() ?? string.Empty;
                    
                    // Get whenCreated as string
                    var createdProp = entry.Properties["whenCreated"];
                    if (createdProp.Count > 0)
                        result.Created = DateTime.TryParse(createdProp[0]?.ToString(), out var created) ? created : DateTime.MinValue;
                    
                    // Get memberOf
                    var memberOfProp = entry.Properties["memberOf"];
                    if (memberOfProp.Count > 0)
                    {
                        var members = new List<string>();
                        foreach (var member in memberOfProp)
                            members.Add(member?.ToString() ?? string.Empty);
                        result.MemberOf = string.Join("; ", members);
                    }
                    
                    // Get LAPS password (simple string)
                    result.LapsPassword = entry.Properties["ms-Mcs-AdmPwd"].Value?.ToString() ?? string.Empty;
                    
                    // Get primaryGroupID
                    var primaryGroupProp = entry.Properties["primaryGroupID"];
                    if (primaryGroupProp.Count > 0 && int.TryParse(primaryGroupProp[0]?.ToString(), out var pgid))
                        result.PrimaryGroup = pgid == 513 ? "Domain Computers" : $"RID {pgid}";

                    result.LastLogonDate = TryParseAdFileTime(entry.Properties["lastLogonTimestamp"]);
                    result.LastLogon = TryParseAdFileTime(entry.Properties["lastLogon"]);
                    result.LastBadPasswordAttempt = TryParseAdFileTime(entry.Properties["badPasswordTime"]);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error getting computer attributes: {ex.Message}");
            }

            foundComputer.Dispose();

            totalTimer.Stop();
            Console.WriteLine(
                $"Computer search completed. Total: {totalTimer.ElapsedMilliseconds} ms");

            return result;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            Console.WriteLine(
                $"Computer search error: {ex.Message}. Total: {totalTimer.ElapsedMilliseconds} ms");
            throw;
        }
    }

    private static DateTime? TryParseAdFileTime(PropertyValueCollection prop)
    {
        if (prop == null || prop.Count == 0)
            return null;

        if (!long.TryParse(prop[0]?.ToString(), out long fileTime) || fileTime <= 0 || fileTime == long.MaxValue)
            return null;

        try
        {
            return DateTime.FromFileTime(fileTime);
        }
        catch
        {
            return null;
        }
    }

    public List<ComputerInfo> SearchComputersMultiple(
        PrincipalContext context,
        string searchTerm)
    {
        var results = new List<ComputerInfo>();
        var totalTimer = Stopwatch.StartNew();

        try
        {
            string trimmedTerm = searchTerm.Trim();
            int resultLimit = 50;

            // Search by SAM with wildcard
            using (var computerFilter = new ComputerPrincipal(context))
            {
                computerFilter.SamAccountName = $"*{trimmedTerm}*";

                using var searcher = new PrincipalSearcher(computerFilter);
                var allMatches = searcher.FindAll();

                foreach (var match in allMatches)
                {
                    if (results.Count >= resultLimit)
                        break;

                    try
                    {
                        if (match is ComputerPrincipal computer)
                        {
                            // MINIMAL property access - just the 3 core properties
                            var computerInfo = new ComputerInfo
                            {
                                DisplayName = computer.Name ?? string.Empty,
                                SamAccountName = computer.SamAccountName ?? string.Empty,
                                DistinguishedName = computer.DistinguishedName ?? string.Empty
                            };
                            results.Add(computerInfo);
                        }
                    }
                    finally
                    {
                        (match as IDisposable)?.Dispose();
                    }
                }
            }

            Console.WriteLine(
                $"Computer multi-search completed: {totalTimer.ElapsedMilliseconds} ms, Found: {results.Count}");

            return results;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            Console.WriteLine($"Computer multi-search error: {ex.Message}. Total: {totalTimer.ElapsedMilliseconds} ms");
            return results;
        }
    }

    public List<ComputerInfo> SearchComputersExact(
        PrincipalContext context,
        string searchTerm)
    {
        var results = new List<ComputerInfo>();
        var timer = Stopwatch.StartNew();

        try
        {
            string trimmedTerm = searchTerm.Trim();

            // Use PrincipalSearcher - it's already authenticated via context
            using (var computerFilter = new ComputerPrincipal(context))
            {
                computerFilter.SamAccountName = trimmedTerm;

                using var searcher = new PrincipalSearcher(computerFilter);
                var match = searcher.FindOne();

                if (match is ComputerPrincipal computer)
                {
                    // MINIMAL property access - just the 3 core properties, no extra data
                    var computerInfo = new ComputerInfo
                    {
                        DisplayName = computer.Name ?? string.Empty,
                        SamAccountName = computer.SamAccountName ?? string.Empty,
                        DistinguishedName = computer.DistinguishedName ?? string.Empty
                    };
                    results.Add(computerInfo);
                    (match as IDisposable)?.Dispose();
                }
            }

            timer.Stop();
            LastSearchComputersExactLatencyMs = timer.ElapsedMilliseconds;
            Console.WriteLine($"Computer exact search completed: {timer.ElapsedMilliseconds} ms");
            return results;
        }
        catch (Exception ex)
        {
            timer.Stop();
            LastSearchComputersExactLatencyMs = timer.ElapsedMilliseconds;
            Console.WriteLine($"Computer exact search error: {ex.Message}");
            return results;
        }
    }

    public List<ComputerInfo> SearchComputersPartial(
        PrincipalContext context,
        string searchTerm)
    {
        var results = new List<ComputerInfo>();
        var totalTimer = Stopwatch.StartNew();

        try
        {
            string trimmedTerm = searchTerm.Trim();
            int resultLimit = 50;

            void SearchBySamPattern(string samPattern)
            {
                using var computerFilter = new ComputerPrincipal(context);
                computerFilter.SamAccountName = samPattern;

                using var searcher = new PrincipalSearcher(computerFilter);
                var allMatches = searcher.FindAll();

                foreach (var match in allMatches)
                {
                    if (results.Count >= resultLimit)
                        break;

                    try
                    {
                        if (match is ComputerPrincipal computer)
                        {
                            // MINIMAL property access - just the 3 core properties
                            var computerInfo = new ComputerInfo
                            {
                                DisplayName = computer.Name ?? string.Empty,
                                SamAccountName = computer.SamAccountName ?? string.Empty,
                                DistinguishedName = computer.DistinguishedName ?? string.Empty
                            };
                            results.Add(computerInfo);
                        }
                    }
                    finally
                    {
                        (match as IDisposable)?.Dispose();
                    }
                }
            }

            // First pass: prefix match (usually much faster and sufficient)
            SearchBySamPattern($"{trimmedTerm}*");

            // Fallback: contains match only if prefix returned nothing
            if (results.Count == 0)
            {
                SearchBySamPattern($"*{trimmedTerm}*");
            }

            totalTimer.Stop();
            LastSearchComputersPartialLatencyMs = totalTimer.ElapsedMilliseconds;

            Console.WriteLine(
                $"Computer partial search completed: {totalTimer.ElapsedMilliseconds} ms, Found: {results.Count}");

            return results;
        }
        catch (Exception ex)
        {
            totalTimer.Stop();
            LastSearchComputersPartialLatencyMs = totalTimer.ElapsedMilliseconds;
            Console.WriteLine($"Computer partial search error: {ex.Message}");
            return results;
        }
    }
}
