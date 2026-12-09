using System;
using System.Collections.Generic;
using System.DirectoryServices;
using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace ADToolbox.Core.Services;

public class OrganizationalUnit
{
    public string Name { get; set; } = "";
    public string DistinguishedName { get; set; } = "";
    public string DisplayPath { get; set; } = "";
    public List<OrganizationalUnit> Children { get; set; } = new();
}

public class OrganizationalUnitService
{
    private Dictionary<string, List<OrganizationalUnit>> _ouCache = new();
    private readonly object _cacheLock = new object();
    private static readonly object _logFileLock = new object();

    // Logging must never impact OU retrieval results.
    private static class File
    {
        public static void AppendAllText(string path, string contents)
        {
            // Logging disabled temporarily.
            // Intentionally no-op so OU retrieval is never affected by log I/O.
            return;
        }

        public static bool Exists(string path)
            => global::System.IO.File.Exists(path);

        public static string ReadAllText(string path)
            => global::System.IO.File.ReadAllText(path);

        public static void WriteAllText(string path, string contents)
            => global::System.IO.File.WriteAllText(path, contents);

        public static void Delete(string path)
            => global::System.IO.File.Delete(path);
    }

    /// <summary>
    /// Get all OUs for a domain asynchronously (with caching)
    /// </summary>
    public async Task<List<OrganizationalUnit>> GetAllOUsAsync(string domain)
    {
        // Check cache first
        lock (_cacheLock)
        {
            if (_ouCache.ContainsKey(domain))
            {
                return _ouCache[domain];
            }
        }

        // Load from AD on background thread
        var ous = await Task.Run(() => GetAllOUsSync(domain));

        // Cache the results
        lock (_cacheLock)
        {
            _ouCache[domain] = ous;
        }

        return ous;
    }

    /// <summary>
    /// Get all OUs using authenticated PrincipalContext (preferred - has credentials)
    /// </summary>
    public async Task<List<OrganizationalUnit>> GetAllOUsAsync(PrincipalContext context)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        // Check cache first
        lock (_cacheLock)
        {
            if (_ouCache.ContainsKey(context.Name))
            {
                return _ouCache[context.Name];
            }
        }

        // Load from AD on background thread with context
        var ous = await Task.Run(() => GetAllOUsSyncWithContext(context));

        // Cache the results
        lock (_cacheLock)
        {
            _ouCache[context.Name] = ous;
        }

        return ous;
    }

    /// <summary>
    /// Get all OUs with explicit credentials for DirectoryEntry authentication
    /// </summary>
    public async Task<List<OrganizationalUnit>> GetAllOUsAsync(PrincipalContext context, string username, string password)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        // Check cache first
        lock (_cacheLock)
        {
            if (_ouCache.ContainsKey(context.Name))
            {
                return _ouCache[context.Name];
            }
        }

        // Load from AD on background thread with credentials
        var ous = await Task.Run(() => GetAllOUsSyncWithContext(context, username, password));

        // Cache the results
        lock (_cacheLock)
        {
            _ouCache[context.Name] = ous;
        }

        return ous;
    }

    /// <summary>
    /// Synchronous OU retrieval (runs on background thread)
    /// </summary>
    private List<OrganizationalUnit> GetAllOUsSync(string domain)
    {
        var logFile = Path.Combine(Path.GetTempPath(), "adtoolbox_search.log");
        
        try
        {
            var msg = $"\n[{DateTime.Now:HH:mm:ss.fff}] ========== SERVICE: GetAllOUsSync ==========\n" +
                     $"Domain: '{domain}'\n" +
                     $"LDAP Path: 'LDAP://{domain}'\n";
            File.AppendAllText(logFile, msg);
            Console.WriteLine(msg);
            
            var root = new OrganizationalUnit
            {
                Name = domain,
                DistinguishedName = GetDomainDN(domain),
                DisplayPath = domain
            };

            // Query all OUs in the domain
            // Use current user's credentials (implicit from app context)
            using (var entry = new DirectoryEntry($"LDAP://{domain}", null, null, AuthenticationTypes.Secure))
            {
                File.AppendAllText(logFile, $"DirectoryEntry created with AuthenticationTypes.Secure\n");
                
                using (var searcher = new DirectorySearcher(entry))
                {
                    searcher.Filter = "(objectClass=organizationalUnit)";
                    searcher.SearchScope = SearchScope.Subtree;
                    searcher.PropertiesToLoad.Add("distinguishedName");
                    searcher.PropertiesToLoad.Add("name");

                    File.AppendAllText(logFile, $"DirectorySearcher configured: Filter='{searcher.Filter}'\n");
                    Console.WriteLine($"[SERVICE] Executing search with filter: {searcher.Filter}");
                    
                    var results = new List<OrganizationalUnit>();
                    var resultCount = 0;

                    foreach (SearchResult result in searcher.FindAll())
                    {
                        resultCount++;
                        var dn = result.Properties["distinguishedName"][0]?.ToString() ?? "";
                        var name = result.Properties["name"][0]?.ToString() ?? "";

                        results.Add(new OrganizationalUnit
                        {
                            Name = name,
                            DistinguishedName = dn,
                            DisplayPath = BuildDisplayPath(dn)
                        });
                    }

                    File.AppendAllText(logFile, $"SearchResult.FindAll() returned {resultCount} OUs\n");
                    Console.WriteLine($"[SERVICE] Found {resultCount} OUs");
                    
                    if (results.Count > 0)
                    {
                        for (int i = 0; i < Math.Min(5, results.Count); i++)
                        {
                            File.AppendAllText(logFile, $"  Result[{i}]: {results[i].DisplayPath}\n");
                        }
                    }
                    
                    var sorted = results.OrderBy(o => o.DisplayPath).ToList();
                    File.AppendAllText(logFile, $"Returning {sorted.Count} OUs (sorted)\n[SERVICE END]\n");
                    return sorted;
                }
            }
        }
        catch (Exception ex)
        {
            var errorMsg = $"[SERVICE ERROR] Exception in GetAllOUsSync:\n" +
                          $"  Type: {ex.GetType().Name}\n" +
                          $"  Message: {ex.Message}\n" +
                          $"  StackTrace: {ex.StackTrace}\n";
            File.AppendAllText(logFile, errorMsg);
            Console.WriteLine(errorMsg);
            return new List<OrganizationalUnit>();
        }
    }

    /// <summary>
    /// Synchronous OU retrieval using authenticated PrincipalContext (runs on background thread)
    /// </summary>
    private List<OrganizationalUnit> GetAllOUsSyncWithContext(PrincipalContext context)
    {
        var logFile = Path.Combine(Path.GetTempPath(), "adtoolbox_search.log");
        
        try
        {
            var msg = $"\n[{DateTime.Now:HH:mm:ss.fff}] ========== SERVICE: GetAllOUsSyncWithContext (no creds) ==========\n" +
                     $"Domain: '{context.Name}'\n" +
                     $"ConnectedServer: '{context.ConnectedServer}'\n";
            File.AppendAllText(logFile, msg);
            Console.WriteLine(msg);
            
            // Fallback to domain-only search
            return GetAllOUsSync(context.Name);
        }
        catch (Exception ex)
        {
            var errorMsg = $"[SERVICE ERROR] Exception in GetAllOUsSyncWithContext (no creds):\n" +
                          $"  Type: {ex.GetType().Name}\n" +
                          $"  Message: {ex.Message}\n";
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "adtoolbox_search.log"), errorMsg);
            return new List<OrganizationalUnit>();
        }
    }

    /// <summary>
    /// Synchronous OU retrieval with explicit credentials for DirectoryEntry (runs on background thread)
    /// </summary>
    private List<OrganizationalUnit> GetAllOUsSyncWithContext(PrincipalContext context, string username, string password)
    {
        var logFile = Path.Combine(Path.GetTempPath(), "adtoolbox_search.log");
        
        try
        {
            var msg = $"\n[{DateTime.Now:HH:mm:ss.fff}] ========== SERVICE: GetAllOUsSyncWithContext (WITH CREDS) ==========\n" +
                     $"Domain: '{context.Name}'\n" +
                     $"Username: '{username}'\n" +
                     $"ConnectedServer: '{context.ConnectedServer}'\n";
            File.AppendAllText(logFile, msg);
            Console.WriteLine(msg);
            
            // Create DirectoryEntry with explicit credentials
            string ldapPath = $"LDAP://{context.ConnectedServer}";
            File.AppendAllText(logFile, $"Creating DirectoryEntry with path: '{ldapPath}' and credentials\n");
            
            var credentials = new System.Net.NetworkCredential(username, password);
            using (var entry = new DirectoryEntry(ldapPath, username, password, AuthenticationTypes.Secure))
            {
                File.AppendAllText(logFile, $"DirectoryEntry created with credentials\n");
                Console.WriteLine($"[SERVICE] DirectoryEntry created with auth for {ldapPath}");
                
                using (var searcher = new DirectorySearcher(entry))
                {
                    searcher.Filter = "(objectClass=organizationalUnit)";
                    searcher.SearchScope = SearchScope.Subtree;
                    searcher.PropertiesToLoad.Add("distinguishedName");
                    searcher.PropertiesToLoad.Add("name");

                    File.AppendAllText(logFile, $"DirectorySearcher configured: Filter='{searcher.Filter}'\n");
                    Console.WriteLine($"[SERVICE] Executing search with filter: {searcher.Filter}");
                    
                    var results = new List<OrganizationalUnit>();
                    var resultCount = 0;

                    foreach (SearchResult result in searcher.FindAll())
                    {
                        resultCount++;
                        var dn = result.Properties["distinguishedName"][0]?.ToString() ?? "";
                        var name = result.Properties["name"][0]?.ToString() ?? "";

                        results.Add(new OrganizationalUnit
                        {
                            Name = name,
                            DistinguishedName = dn,
                            DisplayPath = BuildDisplayPath(dn)
                        });
                    }

                    File.AppendAllText(logFile, $"DirectorySearcher.FindAll() returned {resultCount} OUs\n");
                    Console.WriteLine($"[SERVICE] Found {resultCount} OUs with authenticated search");
                    
                    if (results.Count > 0)
                    {
                        for (int i = 0; i < Math.Min(5, results.Count); i++)
                        {
                            File.AppendAllText(logFile, $"  Result[{i}]: {results[i].DisplayPath}\n");
                        }
                        if (results.Count > 5)
                        {
                            File.AppendAllText(logFile, $"  ... and {results.Count - 5} more OUs\n");
                        }
                    }
                    
                    var sorted = results.OrderBy(o => o.DisplayPath).ToList();
                    File.AppendAllText(logFile, $"Returning {sorted.Count} OUs (sorted) [SERVICE END]\n");
                    return sorted;
                }
            }
        }
        catch (Exception ex)
        {
            var errorMsg = $"[SERVICE ERROR] Exception in GetAllOUsSyncWithContext (WITH CREDS):\n" +
                          $"  Type: {ex.GetType().Name}\n" +
                          $"  Message: {ex.Message}\n" +
                          $"  StackTrace: {ex.StackTrace}\n";
            File.AppendAllText(logFile, errorMsg);
            Console.WriteLine(errorMsg);
            return new List<OrganizationalUnit>();
        }
    }
    public async Task<List<OrganizationalUnit>> SearchOUsAsync(string domain, string searchTerm)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            return await GetAllOUsAsync(domain);
        }

        var allOUs = await GetAllOUsAsync(domain);
        var searchLower = searchTerm.ToLower();

        return allOUs
            .Where(ou => 
                ou.Name.ToLower().Contains(searchLower) ||
                ou.DisplayPath.ToLower().Contains(searchLower) ||
                ou.DistinguishedName.ToLower().Contains(searchLower))
            .OrderBy(ou => ou.DisplayPath)
            .ToList();
    }

    /// <summary>
    /// Get OUs as a hierarchical tree structure
    /// </summary>
    public async Task<OrganizationalUnit> GetOUTreeAsync(string domain)
    {
        var allOUs = await GetAllOUsAsync(domain);

        var root = new OrganizationalUnit
        {
            Name = domain,
            DistinguishedName = GetDomainDN(domain),
            DisplayPath = domain
        };

        // Build tree from flat list
        BuildTree(root, allOUs);
        return root;
    }

    /// <summary>
    /// Get OUs as a hierarchical tree structure using authenticated PrincipalContext
    /// </summary>
    public async Task<OrganizationalUnit> GetOUTreeAsync(PrincipalContext context)
    {
        if (context == null)
            throw new ArgumentNullException(nameof(context));

        var allOUs = await GetAllOUsAsync(context);

        var root = new OrganizationalUnit
        {
            Name = context.Name,
            DistinguishedName = GetDomainDN(context.Name),
            DisplayPath = context.Name
        };

        // Build tree from flat list
        BuildTree(root, allOUs);
        return root;
    }

    private void BuildTree(OrganizationalUnit parent, List<OrganizationalUnit> allOUs)
    {
        var parentDN = parent.DistinguishedName;

        // Find direct children (OUs whose parent is this OU)
        var children = allOUs
            .Where(ou => GetParentOU(ou.DistinguishedName) == parentDN)
            .OrderBy(ou => ou.Name)
            .ToList();

        foreach (var child in children)
        {
            parent.Children.Add(child);
            // Recursively build children
            BuildTree(child, allOUs);
        }
    }

    private string GetParentOU(string distinguishedName)
    {
        var parts = distinguishedName.Split(',');
        if (parts.Length <= 1)
            return "";

        return string.Join(",", parts.Skip(1));
    }

    private string GetDomainDN(string domain)
    {
        return "DC=" + domain.Replace(".", ",DC=");
    }

    private string BuildDisplayPath(string distinguishedName)
    {
        var parts = distinguishedName.Split(',');
        var ouParts = new List<string>();

        foreach (var part in parts)
        {
            if (part.StartsWith("OU="))
            {
                ouParts.Add(part.Substring(3));
            }
        }

        ouParts.Reverse();
        return string.Join(" > ", ouParts);
    }

    /// <summary>
    /// Clear cache (useful for manual refresh)
    /// </summary>
    public void ClearCache()
    {
        lock (_cacheLock)
        {
            _ouCache.Clear();
        }
    }

    /// <summary>
    /// Clear cache for specific domain
    /// </summary>
    public void ClearCache(string domain)
    {
        lock (_cacheLock)
        {
            _ouCache.Remove(domain);
        }
    }
}
