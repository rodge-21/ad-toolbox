using System;
using System.DirectoryServices.AccountManagement;
using ADToolbox.Core.Models;

namespace ADToolbox.Core.Services;

/// <summary>
/// Central service provider - ensures all AD services use authenticated PrincipalContext.
/// Prevents unauthenticated DirectoryEntry calls that cause silent failures and account lockouts.
/// </summary>
public class ServiceProvider
{
    private readonly PrincipalContext? _context;
    private readonly string? _domain;
    
    // Lazy-loaded cached services
    private AdAuthenticationService? _authService;
    private AdUserSearchService? _userSearchService;
    private OrganizationalUnitService? _ouService;
    private GroupManagementService? _groupService;
    private MoveObjectService? _moveService;
    private BulkImportService? _bulkImportService;

    /// <summary>
    /// Create provider with authenticated PrincipalContext (PREFERRED)
    /// </summary>
    public ServiceProvider(PrincipalContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _domain = context.Name;
    }

    /// <summary>
    /// Create provider with domain only (fallback for scenarios without session)
    /// WARNING: Services may fail with authentication errors
    /// </summary>
    public ServiceProvider(string domain)
    {
        _domain = domain ?? throw new ArgumentNullException(nameof(domain));
        _context = null;
    }

    /// <summary>
    /// Get PrincipalContext if available
    /// </summary>
    public PrincipalContext? Context => _context;

    /// <summary>
    /// Get domain name
    /// </summary>
    public string Domain => _domain ?? throw new InvalidOperationException("Domain not set");

    /// <summary>
    /// Check if this provider has authenticated context
    /// </summary>
    public bool IsAuthenticated => _context != null;

    // Service accessors - all cached

    public AdAuthenticationService AuthenticationService
    {
        get
        {
            _authService ??= new AdAuthenticationService();
            return _authService;
        }
    }

    public AdUserSearchService UserSearchService
    {
        get
        {
            _userSearchService ??= new AdUserSearchService();
            return _userSearchService;
        }
    }

    public OrganizationalUnitService OrganizationalUnitService
    {
        get
        {
            _ouService ??= new OrganizationalUnitService();
            return _ouService;
        }
    }

    public GroupManagementService GroupManagementService
    {
        get
        {
            _groupService ??= new GroupManagementService();
            return _groupService;
        }
    }

    public MoveObjectService MoveObjectService
    {
        get
        {
            _moveService ??= new MoveObjectService();
            return _moveService;
        }
    }

    public BulkImportService BulkImportService
    {
        get
        {
            _bulkImportService ??= new BulkImportService();
            return _bulkImportService;
        }
    }

    /// <summary>
    /// Helper: Execute user search with or without context
    /// </summary>
    public async System.Threading.Tasks.Task<System.Collections.Generic.List<UserInfo>> SearchUsersAsync(string searchTerm)
    {
        if (_context != null)
        {
            return await System.Threading.Tasks.Task.Run(() => UserSearchService.SearchUsersMultiple(_context, searchTerm));
        }
        else
        {
            throw new InvalidOperationException("User search requires authenticated context. No session available.");
        }
    }

    /// <summary>
    /// Helper: Load OUs with or without context
    /// </summary>
    public async System.Threading.Tasks.Task<System.Collections.Generic.List<OrganizationalUnit>> GetAllOUsAsync()
    {
        if (_context != null)
        {
            return await OrganizationalUnitService.GetAllOUsAsync(_context);
        }
        else
        {
            return await OrganizationalUnitService.GetAllOUsAsync(_domain!);
        }
    }

    /// <summary>
    /// Helper: Move object with or without context
    /// </summary>
    public async System.Threading.Tasks.Task<string> MoveObjectAsync(string objectDN, string targetOUDN)
    {
        if (_context != null)
        {
            return await MoveObjectService.MoveObjectAsync(_domain!, objectDN, targetOUDN, _context);
        }
        else
        {
            throw new InvalidOperationException("Move operation requires authenticated context. No session available.");
        }
    }
}
