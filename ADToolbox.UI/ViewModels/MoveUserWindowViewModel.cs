using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;
using Avalonia.Media;

namespace ADToolbox.UI.ViewModels;

public partial class MoveUserWindowViewModel : ViewModelBase
{
    private string _username = "";
    public string Username
    {
        get => _username;
        set => SetProperty(ref _username, value);
    }

    private string _currentOU = "";
    public string CurrentOU
    {
        get => _currentOU;
        set => SetProperty(ref _currentOU, value);
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                // Notify that IsSearching changed (it's a computed property)
                OnPropertyChanged(nameof(IsSearching));
                // Trigger search on text change - no debounce for better UX
                var generation = Interlocked.Increment(ref _searchGeneration);
                _ = PerformSearchAsync(value, generation);
            }
        }
    }

    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    private ObservableCollection<OrganizationalUnit> _searchResults = new();
    public ObservableCollection<OrganizationalUnit> SearchResults
    {
        get => _searchResults;
        set => SetProperty(ref _searchResults, value);
    }

    public bool HasSearchResults => SearchResults.Count > 0;
    public bool HasNoSearchResults => IsSearching && SearchResults.Count == 0;

    private ObservableCollection<OrganizationalUnit> _allOUs = new();
    public ObservableCollection<OrganizationalUnit> AllOUs
    {
        get => _allOUs;
        set => SetProperty(ref _allOUs, value);
    }

    private OrganizationalUnit? _ouTree;
    public OrganizationalUnit? OUTree
    {
        get => _ouTree;
        set => SetProperty(ref _ouTree, value);
    }

    private OrganizationalUnit? _selectedOU;
    public OrganizationalUnit? SelectedOU
    {
        get => _selectedOU;
        set
        {
            Console.WriteLine($"[MoveUserWindowViewModel.SelectedOU] Setter called with value={value?.DisplayPath}");
            if (SetProperty(ref _selectedOU, value))
            {
                TargetOU = value?.DistinguishedName ?? "";
                TargetOUDisplay = value?.DisplayPath ?? "";
                Console.WriteLine($"[MoveUserWindowViewModel.SelectedOU] Set: TargetOU='{TargetOU}'");
                Console.WriteLine($"[MoveUserWindowViewModel.SelectedOU] Set: TargetOUDisplay='{TargetOUDisplay}'");
                // Update status on selection
                StatusMessage = $"Selected: {value?.DisplayPath}";
                StatusColor = Brushes.LimeGreen;
            }
            else
            {
                Console.WriteLine($"[MoveUserWindowViewModel.SelectedOU] SetProperty returned false (no change)");
            }
        }
    }

    private string _targetOU = "";
    public string TargetOU
    {
        get => _targetOU;
        set 
        { 
            Console.WriteLine($"[MoveUserWindowViewModel.TargetOU] Setter called with value='{value}'");
            if (SetProperty(ref _targetOU, value))
            {
                Console.WriteLine($"[MoveUserWindowViewModel.TargetOU] SetProperty succeeded, now _targetOU='{_targetOU}'");
            }
            else
            {
                Console.WriteLine($"[MoveUserWindowViewModel.TargetOU] SetProperty returned false (no change)");
            }
        }
    }

    private string _targetOUDisplay = "";
    public string TargetOUDisplay
    {
        get => _targetOUDisplay;
        set => SetProperty(ref _targetOUDisplay, value);
    }

    private string _statusMessage = "";
    public string StatusMessage
    {
        get => _statusMessage;
        set => SetProperty(ref _statusMessage, value);
    }

    private IBrush _statusColor = Brushes.White;
    public IBrush StatusColor
    {
        get => _statusColor;
        set => SetProperty(ref _statusColor, value);
    }

    private bool _isLoading = false;
    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    private bool _isMoving = false;
    public bool IsMoving
    {
        get => _isMoving;
        set => SetProperty(ref _isMoving, value);
    }

    private bool _moveCompleted;
    public bool MoveCompleted
    {
        get => _moveCompleted;
        set => SetProperty(ref _moveCompleted, value);
    }

    private string _psCommandOutput = "";
    public string PSCommandOutput
    {
        get => _psCommandOutput;
        set => SetProperty(ref _psCommandOutput, value);
    }

    private readonly string _domain;
    private readonly string _objectDN;
    private readonly ConnectionSession? _session;
    private readonly OrganizationalUnitService _ouService = new();
    private readonly MoveObjectService _moveService = new();
    private int _searchGeneration;

    private static readonly object _logFileSync = new();

    // Safety wrapper: any File.AppendAllText(...) in this ViewModel resolves here,
    // making logging non-fatal and non-blocking.
    private static class File
    {
        public static bool Exists(string path)
            => global::System.IO.File.Exists(path);

        public static string ReadAllText(string path)
            => global::System.IO.File.ReadAllText(path);

        public static void WriteAllText(string path, string contents)
            => global::System.IO.File.WriteAllText(path, contents);

        public static void Delete(string path)
            => global::System.IO.File.Delete(path);

        public static void AppendAllText(string path, string contents)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    using var stream = new global::System.IO.FileStream(
                        path,
                        global::System.IO.FileMode.Append,
                        global::System.IO.FileAccess.Write,
                        global::System.IO.FileShare.ReadWrite | global::System.IO.FileShare.Delete);
                    using var writer = new global::System.IO.StreamWriter(stream);
                    writer.Write(contents);
                }
                catch
                {
                    // Never throw from logging.
                }
            });
        }
    }

    private static void TryAppendLog(string message)
    {
        try
        {
            var logFile = Path.Combine(Path.GetTempPath(), "adtoolbox_search.log");
            File.AppendAllText(logFile, message);
        }
        catch
        {
            // Logging must never break OU search/move workflow.
        }
    }

    public MoveUserWindowViewModel(
        string username,
        string currentOU,
        string objectDN,
        string domain,
        ConnectionSession? session = null)
    {
        Username = username;
        CurrentOU = currentOU;
        _objectDN = objectDN;
        _domain = domain;
        _session = session;

        StatusMessage = "Loading organizational units...";
        StatusColor = Brushes.Yellow;
        IsLoading = true;

        // Load OUs in background
        _ = LoadOUsAsync();
    }

    private async Task LoadOUsAsync()
    {
        try
        {
            var msg = $"\n[{DateTime.Now:HH:mm:ss.fff}] ========== OU LOAD START ==========\n" +
                     $"Domain: '{_domain}'\n" +
                     $"Username: '{Username}'\n" +
                     $"HasSession: {_session != null}\n";
            TryAppendLog(msg);
            Console.WriteLine(msg);
            
            StatusMessage = "Loading OUs from AD...";
            StatusColor = Brushes.Yellow;
            
            // Load OUs - use authenticated context with credentials if available
            List<OrganizationalUnit> allOUs;
            if (_session?.Context != null)
            {
                TryAppendLog($"Using authenticated PrincipalContext from session with credentials\n");
                // Pass username and password for DirectoryEntry authentication
                allOUs = await _ouService.GetAllOUsAsync(_session.Context, _session.Username, _session.GetPassword());
                // Also load tree with context
                var tree = await _ouService.GetOUTreeAsync(_session.Context);
                OUTree = tree;
            }
            else
            {
                TryAppendLog($"No session context, using domain-only approach\n");
                allOUs = await _ouService.GetAllOUsAsync(_domain);
                // Load tree without context
                var tree = await _ouService.GetOUTreeAsync(_domain);
                OUTree = tree;
            }
            
            TryAppendLog($"GetOUTreeAsync completed, tree={OUTree}\n");

            TryAppendLog($"GetAllOUsAsync returned {allOUs.Count} OUs\n");
            Console.WriteLine($"[OU LOAD] GetAllOUsAsync returned {allOUs.Count} OUs");
            
            if (allOUs.Count > 0)
            {
                for (int i = 0; i < Math.Min(10, allOUs.Count); i++)
                {
                    TryAppendLog($"  OU[{i}]: Name='{allOUs[i].Name}' | Path='{allOUs[i].DisplayPath}'\n");
                }
            }
            else
            {
                TryAppendLog("WARNING: Service returned 0 OUs! Check domain name and AD connectivity.\n");
            }
            
            AllOUs = new ObservableCollection<OrganizationalUnit>(allOUs);

            StatusMessage = $"Ready. Browse OUs or search for '{Username}' ({AllOUs.Count} OUs available)";
            StatusColor = Brushes.LimeGreen;
            IsLoading = false;
            
            TryAppendLog($"AllOUs populated with {AllOUs.Count} OUs, IsLoading=false\n[OU LOAD END]\n");
        }
        catch (Exception ex)
        {
            var errorMsg = $"[OU LOAD ERROR] {ex.Message}\n{ex.StackTrace}\n";
            TryAppendLog(errorMsg);
            Console.WriteLine(errorMsg);
            StatusMessage = $"Error loading OUs: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
            IsLoading = false;
        }
    }

    public async Task PerformSearchAsync(string searchTerm, int generation)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
        {
            if (generation != Volatile.Read(ref _searchGeneration))
                return;

            // Clear search results when empty
            SearchResults.Clear();
            OnPropertyChanged(nameof(HasSearchResults));
            OnPropertyChanged(nameof(HasNoSearchResults));
            StatusMessage = $"Ready. Browse OUs for '{Username}' ({AllOUs.Count} OUs available)";
            StatusColor = Brushes.LimeGreen;
            return;
        }

        try
        {
            var logEntry = $"\n[{DateTime.Now:HH:mm:ss.fff}] ========== SEARCH START ==========\n" +
                          $"SearchTerm: '{searchTerm}'\n" +
                          $"AllOUs.Count: {AllOUs.Count}\n";
            
            TryAppendLog(logEntry);
            Console.WriteLine(logEntry);
            
            // If AllOUs is empty, try to reload it
            if (AllOUs.Count == 0)
            {
                TryAppendLog("AllOUs is empty, reloading from service...\n");
                var allOUs = await _ouService.GetAllOUsAsync(_domain);
                TryAppendLog($"Service returned {allOUs.Count} OUs\n");
                
                if (allOUs.Count > 0)
                {
                    // Log first 5 OUs
                    for (int i = 0; i < Math.Min(5, allOUs.Count); i++)
                    {
                        var ou = allOUs[i];
                        TryAppendLog($"  [{i}] Name='{ou.Name}' | DisplayPath='{ou.DisplayPath}' | DN='{ou.DistinguishedName}'\n");
                    }
                }
                
                AllOUs = new ObservableCollection<OrganizationalUnit>(allOUs);
                TryAppendLog($"AllOUs collection updated with {AllOUs.Count} OUs\n");
            }
            else
            {
                TryAppendLog($"AllOUs already has {AllOUs.Count} OUs\n");
                // Log first 5 existing OUs
                for (int i = 0; i < Math.Min(5, AllOUs.Count); i++)
                {
                    var ou = AllOUs[i];
                    TryAppendLog($"  [{i}] Name='{ou.Name}' | DisplayPath='{ou.DisplayPath}' | DN='{ou.DistinguishedName}'\n");
                }
            }
            
            // Search directly from AllOUs collection
            var searchLower = searchTerm.ToLower();
            TryAppendLog($"Searching for '{searchLower}' in Name/DisplayPath/DN...\n");
            
            var filtered = AllOUs
                .Where(ou => 
                {
                    bool match = (ou.Name ?? "").ToLower().Contains(searchLower) ||
                                 (ou.DisplayPath ?? "").ToLower().Contains(searchLower) ||
                                 (ou.DistinguishedName ?? "").ToLower().Contains(searchLower);
                    return match;
                })
                .OrderBy(ou => ou.DisplayPath)
                .ToList();
            
            TryAppendLog($"Found {filtered.Count} results\n");
            if (filtered.Count > 0)
            {
                for (int i = 0; i < Math.Min(10, filtered.Count); i++)
                {
                    TryAppendLog($"  Match[{i}]: {filtered[i].DisplayPath}\n");
                }
            }
            else
            {
                TryAppendLog("NO MATCHES FOUND\n");
                // Log all OUs to see what we're searching
                TryAppendLog("\nDEBUG: All OUs in collection:\n");
                for (int i = 0; i < Math.Min(20, AllOUs.Count); i++)
                {
                    var ou = AllOUs[i];
                    TryAppendLog($"  [{i}] Name='{ou.Name}' | Path='{ou.DisplayPath}'\n");
                }
            }
            
            if (generation != Volatile.Read(ref _searchGeneration))
                return;

            // Update UI
            SearchResults.Clear();
            foreach (var ou in filtered)
            {
                SearchResults.Add(ou);
            }
            
            // Notify dependent properties
            OnPropertyChanged(nameof(HasSearchResults));
            OnPropertyChanged(nameof(HasNoSearchResults));
            
            StatusMessage = $"Found {SearchResults.Count} OU(s) matching '{searchTerm}'";
            StatusColor = Brushes.LimeGreen;
            TryAppendLog($"StatusMessage: {StatusMessage}\n[SEARCH END]\n");
        }
        catch (Exception ex)
        {
            var errorMsg = $"[SEARCH ERROR] {ex.Message}\n{ex.StackTrace}\n";
            TryAppendLog(errorMsg);
            Console.WriteLine(errorMsg);
            
            StatusMessage = $"Search error: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
            SearchResults.Clear();
            OnPropertyChanged(nameof(HasSearchResults));
            OnPropertyChanged(nameof(HasNoSearchResults));
        }
    }

    public async Task UpdateSearchResults()
    {
        var generation = Interlocked.Increment(ref _searchGeneration);
        await PerformSearchAsync(SearchText, generation);
    }

    [RelayCommand]
    private async Task MoveUser()
    {
        if (string.IsNullOrWhiteSpace(TargetOU))
        {
            StatusMessage = "Please select a target OU.";
            StatusColor = Brushes.OrangeRed;
            return;
        }

        if (TargetOU == CurrentOU)
        {
            StatusMessage = "Target OU is the same as current OU.";
            StatusColor = Brushes.OrangeRed;
            return;
        }

        IsMoving = true;
        MoveCompleted = false;
        StatusMessage = "Moving object...";
        StatusColor = Brushes.Yellow;
        PSCommandOutput = ""; // Clear previous output

        try
        {
            // Set log callback before executing move
            _moveService.SetLogCallback(msg => PSCommandOutput += msg);

            // Execute move on background thread using PrincipalContext from session with credentials
            string result;
            if (_session is not null)
            {
                result = await _moveService.MoveObjectAsync(
                    _domain,
                    _objectDN,
                    TargetOU,
                    _session.Context,
                    _session.Username,
                    _session.GetPassword());
            }
            else
            {
                result = "Error: No active session. Cannot move object.";
            }

            if (result.StartsWith("Success"))
            {
                StatusMessage = "✓ " + result;
                StatusColor = Brushes.LimeGreen;
                CurrentOU = TargetOU;
                MoveCompleted = true;
            }
            else
            {
                StatusMessage = result;
                StatusColor = Brushes.OrangeRed;
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
            StatusColor = Brushes.OrangeRed;
        }
        finally
        {
            IsMoving = false;
        }
    }

    [RelayCommand]
    private void CancelMove()
    {
        // This will be handled by code-behind
    }
}
