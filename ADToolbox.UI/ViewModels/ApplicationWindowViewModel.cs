using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Avalonia.Threading;
using ADToolbox.Core.Models;
using ADToolbox.Core.Services;
using CommunityToolkit.Mvvm.Input;

namespace ADToolbox.UI.ViewModels;

public partial class ApplicationWindowViewModel : ViewModelBase
{
    private readonly AdUserSearchService _userSearchService = new();
    private readonly object _searchOperationGate = new();
    private const int UiBatchSize = 10;
    private static readonly string TimingLogFilePath = Path.Combine(Path.GetTempPath(), "ADToolbox_Timing.txt");
    private static int _firstUserQueryLogged;
    private static int _computerSearchWarmed;
    private int _rmojaUsersSearchCount;
    private static readonly Channel<string> TimingLogQueue = Channel.CreateUnbounded<string>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });
    private static int _timingLogWriterStarted;
    private ConnectionSession? _session;
    private CancellationTokenSource? _activeSearchCancellation;
    private int _activeSearchGeneration;
    private DispatcherTimer? _warmupReadinessTimer;
    private bool _isDirectoryServicesReady;

    public ConnectionSession? Session => _session;

    public string Domain =>
        _session?.Domain ?? "Not connected";

    public string Username =>
        _session?.Username ?? "Not connected";

    private string _searchQuery = "";

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                OnPropertyChanged(nameof(CanSearch));
            }
        }
    }

    public ObservableCollection<string> ObjectTypeOptions { get; } =
        new()
        {
            "Users",
            "Computers",
            "Groups"
        };

    private string _selectedObjectType = "Users";

    public string SelectedObjectType
    {
        get => _selectedObjectType;
        set
        {
            if (SetProperty(ref _selectedObjectType, value))
            {
                OnPropertyChanged(nameof(CanSearch));
                OnPropertyChanged(nameof(SearchPlaceholderText));
                OnPropertyChanged(nameof(IsUsersSelected));
                OnPropertyChanged(nameof(IsComputersSelected));
                OnPropertyChanged(nameof(IsGroupsSelected));
            }
        }
    }

    public bool IsUsersSelected => _selectedObjectType == "Users";
    public bool IsComputersSelected => _selectedObjectType == "Computers";
    public bool IsGroupsSelected => _selectedObjectType == "Groups";

    public string SearchPlaceholderText => _selectedObjectType switch
    {
        "Users" => "Search users...",
        "Computers" => "Search computers...",
        "Groups" => "search groups...",
        _ => "Search..."
    };

    public string SearchHintText => "Enter atleast 5 characters...";

    private string _searchStatus = "";

    public string SearchStatus
    {
        get => _searchStatus;
        set => SetProperty(ref _searchStatus, value);
    }

    private ObservableCollection<UserInfo> _searchResults = new();
    public ObservableCollection<UserInfo> SearchResults
    {
        get => _searchResults;
        private set => SetProperty(ref _searchResults, value);
    }
    public ObservableCollection<ComputerInfo> ComputerSearchResults { get; } = new();
    public ObservableCollection<GroupInfo> GroupSearchResults { get; } = new();

    public bool CanSearch =>
        IsDirectoryServicesReady &&
        !string.IsNullOrWhiteSpace(SearchQuery) &&
        SearchQuery.Trim().Length >= 5 &&
        _session?.IsConnected == true;

    public bool IsDirectoryServicesReady
    {
        get => _isDirectoryServicesReady;
        private set
        {
            if (SetProperty(ref _isDirectoryServicesReady, value))
            {
                OnPropertyChanged(nameof(CanSearch));
            }
        }
    }

    [RelayCommand]
    private async Task Search()
    {
        if (_session is null || !_session.IsConnected)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SearchStatus = "Not connected to domain.";
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(SearchQuery))
            return;

        var query = SearchQuery.Trim();
        var selectedObjectType = SelectedObjectType;
        var searchId = Guid.NewGuid().ToString("N");
        var totalSearchTimer = Stopwatch.StartNew();
        var rmojaBenchmarkOccurrence = 0;

        if (selectedObjectType == "Users" && string.Equals(query, "rmoja", StringComparison.OrdinalIgnoreCase))
        {
            rmojaBenchmarkOccurrence = Interlocked.Increment(ref _rmojaUsersSearchCount);
            if (rmojaBenchmarkOccurrence <= 2)
            {
                EnqueueTimingLog($"[BENCHMARK_RMOJA_SESSION] UTC={DateTime.UtcNow:O} Generation=0 SearchId={searchId} Occurrence={rmojaBenchmarkOccurrence} Phase=SEARCH_INVOKED Query='{query}'");
            }
        }

        if (query.Length < 5)
        {
            var shortQueryStatus = selectedObjectType switch
            {
                "Users" => "Search by SamAccountName or the first 5 letters of the user",
                "Computers" => "Search by typing the first 5 letters of the computer...",
                "Groups" => "Search by typing the first 5 letters of the group...",
                _ => "Enter atleast 5 characters..."
            };

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                SearchStatus = shortQueryStatus;
            });

            return;
        }

        var (searchGeneration, searchCts) = BeginSearchOperation();
        var searchToken = searchCts.Token;

        EnqueueTimingLog($"[SEARCH_START] UTC={DateTime.UtcNow:O} Generation={searchGeneration} SearchId={searchId} ObjectType={selectedObjectType} Query='{query}' WasWarmupCompleted={PostAuthWarmupState.IsWarmupCompleted}");

        if (rmojaBenchmarkOccurrence is 1 or 2)
        {
            EnqueueTimingLog($"[BENCHMARK_RMOJA_SESSION] UTC={DateTime.UtcNow:O} Generation={searchGeneration} SearchId={searchId} Occurrence={rmojaBenchmarkOccurrence} Phase=SEARCH_START Query='{query}'");
        }

        void LogSearchEvent(string eventName, string details = "")
        {
            var suffix = string.IsNullOrWhiteSpace(details) ? string.Empty : $" {details}";
            EnqueueTimingLog($"[{eventName}] UTC={DateTime.UtcNow:O} Generation={searchGeneration} SearchId={searchId} ObjectType={selectedObjectType} Query='{query}' ElapsedMsSinceSearchStart={totalSearchTimer.ElapsedMilliseconds}{suffix}");
        }

        async Task<bool> SetStatusIfCurrentAsync(string status)
        {
            return await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!IsCurrentSearch(searchGeneration))
                    return false;

                SearchStatus = status;
                return true;
            });
        }

        async Task<int?> GetVisibleCountIfCurrentAsync()
        {
            return await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (!IsCurrentSearch(searchGeneration))
                    return (int?)null;

                return selectedObjectType switch
                {
                    "Users" => SearchResults.Count,
                    "Computers" => ComputerSearchResults.Count,
                    "Groups" => GroupSearchResults.Count,
                    _ => 0
                };
            });
        }

        var initialUiApplied = await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (!IsCurrentSearch(searchGeneration))
                return false;

            SearchResults.Clear();
            ComputerSearchResults.Clear();
            GroupSearchResults.Clear();
            SearchStatus = $"Searching in {selectedObjectType}...";
            return true;
        });

        if (!initialUiApplied)
        {
            CompleteSearchOperation(searchGeneration, searchCts);
            searchCts.Dispose();
            return;
        }

        var shouldLogFirstUserQuery =
            selectedObjectType == "Users" &&
            Volatile.Read(ref _firstUserQueryLogged) == 0;

        int resultCount = 0;

        try
        {
            if (selectedObjectType == "Users")
            {
                var usersCount = 0;
                var firstUserShown = false;
                var firstUserReceived = false;
                var pendingUsers = new List<UserInfo>(UiBatchSize);

                LogSearchEvent("STREAM_CONSUMPTION_START");

                async Task FlushPendingUsersAsync()
                {
                    if (pendingUsers.Count == 0)
                        return;

                    var batch = pendingUsers.ToArray();
                    pendingUsers.Clear();

                    var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (!IsCurrentSearch(searchGeneration))
                            return false;

                        foreach (var item in batch)
                            SearchResults.Add(item);

                        return true;
                    });

                    if (applied)
                    {
                        LogSearchEvent("BATCH_RENDERED", $"BatchSize={batch.Length} TotalVisibleCount={usersCount + batch.Length}");
                        usersCount += batch.Length;
                    }
                }

                await foreach (var user in _userSearchService.StreamUsersWithFallbackAsync(
                    _session.Context,
                    query,
                    50,
                    includeContainsMatch: true,
                    onTerminalSignal: null,
                    cancellationToken: searchToken))
                {
                    if (!IsCurrentSearch(searchGeneration))
                        return;

                    if (!firstUserReceived)
                    {
                        LogSearchEvent("FIRST_RESULT_RECEIVED", "ResultType=User");
                        firstUserReceived = true;
                    }

                    if (!firstUserShown)
                    {
                        var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (!IsCurrentSearch(searchGeneration))
                                return false;

                            SearchResults.Add(user);
                            return true;
                        });

                        if (!applied)
                            return;

                        LogSearchEvent("FIRST_RESULT_RENDERED", "ResultType=User");
                        if (rmojaBenchmarkOccurrence is 1 or 2)
                        {
                            EnqueueTimingLog($"[BENCHMARK_RMOJA_SESSION] UTC={DateTime.UtcNow:O} Generation={searchGeneration} SearchId={searchId} Occurrence={rmojaBenchmarkOccurrence} Phase=FIRST_RESULT_RENDERED ElapsedMsSinceSearchStart={totalSearchTimer.ElapsedMilliseconds}");
                        }
                        usersCount++;
                        firstUserShown = true;
                    }
                    else
                    {
                        pendingUsers.Add(user);
                        if (pendingUsers.Count >= UiBatchSize)
                            await FlushPendingUsersAsync();
                    }
                }

                await FlushPendingUsersAsync();
                LogSearchEvent("STREAM_CONSUMPTION_COMPLETED", $"TotalVisibleResults={usersCount}");

                if (!IsCurrentSearch(searchGeneration))
                    return;

                if (usersCount == 0)
                {
                    var statusApplied = await SetStatusIfCurrentAsync("No users found with that search term.");
                    if (statusApplied)
                        LogSearchEvent("UI_NO_RESULTS", "TotalVisibleResults=0");
                    return;
                }

                resultCount = usersCount;

                var foundStatusApplied = await SetStatusIfCurrentAsync($"Found {usersCount} user{(usersCount == 1 ? "" : "s")}." );
                if (foundStatusApplied)
                {
                    LogSearchEvent("UI_SUCCESS", $"TotalVisibleResults={usersCount}");
                    if (rmojaBenchmarkOccurrence is 1 or 2)
                    {
                        EnqueueTimingLog($"[BENCHMARK_RMOJA_SESSION] UTC={DateTime.UtcNow:O} Generation={searchGeneration} SearchId={searchId} Occurrence={rmojaBenchmarkOccurrence} Phase=UI_SUCCESS ElapsedMsSinceSearchStart={totalSearchTimer.ElapsedMilliseconds} TotalVisibleResults={usersCount}");
                    }
                }
            }
            else if (selectedObjectType == "Computers")
            {
                // Warmup intentionally disabled for progressive-search race-safety testing.

                var computersCount = 0;
                var firstComputerShown = false;
                var firstComputerReceived = false;
                var pendingComputers = new List<ComputerInfo>(UiBatchSize);

                LogSearchEvent("STREAM_CONSUMPTION_START");

                async Task FlushPendingComputersAsync()
                {
                    if (pendingComputers.Count == 0)
                        return;

                    var batch = pendingComputers.ToArray();
                    pendingComputers.Clear();

                    var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (!IsCurrentSearch(searchGeneration))
                            return false;

                        foreach (var item in batch)
                            ComputerSearchResults.Add(item);

                        return true;
                    });

                    if (applied)
                    {
                        LogSearchEvent("BATCH_RENDERED", $"BatchSize={batch.Length} TotalVisibleCount={computersCount + batch.Length}");
                        computersCount += batch.Length;
                    }
                }

                await foreach (var computer in _userSearchService.StreamComputersPartialAsync(
                    _session.Context,
                    query,
                    50,
                    onTerminalSignal: null,
                    cancellationToken: searchToken))
                {
                    if (!IsCurrentSearch(searchGeneration))
                        return;

                    if (!firstComputerReceived)
                    {
                        LogSearchEvent("FIRST_RESULT_RECEIVED", "ResultType=Computer");
                        firstComputerReceived = true;
                    }

                    if (!firstComputerShown)
                    {
                        var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (!IsCurrentSearch(searchGeneration))
                                return false;

                            ComputerSearchResults.Add(computer);
                            return true;
                        });

                        if (!applied)
                            return;

                        LogSearchEvent("FIRST_RESULT_RENDERED", "ResultType=Computer");
                        computersCount++;
                        firstComputerShown = true;
                    }
                    else
                    {
                        pendingComputers.Add(computer);
                        if (pendingComputers.Count >= UiBatchSize)
                            await FlushPendingComputersAsync();
                    }
                }

                await FlushPendingComputersAsync();
                LogSearchEvent("STREAM_CONSUMPTION_COMPLETED", $"TotalVisibleResults={computersCount}");

                if (!IsCurrentSearch(searchGeneration))
                    return;

                if (computersCount == 0)
                {
                    var statusApplied = await SetStatusIfCurrentAsync("No computers found with that search term.");
                    if (statusApplied)
                        LogSearchEvent("UI_NO_RESULTS", "TotalVisibleResults=0");
                    return;
                }

                var foundStatusApplied = await SetStatusIfCurrentAsync($"Found {computersCount} computer{(computersCount == 1 ? "" : "s")}." );
                if (foundStatusApplied)
                    LogSearchEvent("UI_SUCCESS", $"TotalVisibleResults={computersCount}");
            }
            else if (selectedObjectType == "Groups")
            {
                var groupsCount = 0;
                var firstGroupShown = false;
                var firstGroupReceived = false;
                var pendingGroups = new List<GroupInfo>(UiBatchSize);

                LogSearchEvent("STREAM_CONSUMPTION_START");

                async Task FlushPendingGroupsAsync()
                {
                    if (pendingGroups.Count == 0)
                        return;

                    var batch = pendingGroups.ToArray();
                    pendingGroups.Clear();

                    var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        if (!IsCurrentSearch(searchGeneration))
                            return false;

                        foreach (var item in batch)
                            GroupSearchResults.Add(item);

                        return true;
                    });

                    if (applied)
                    {
                        LogSearchEvent("BATCH_RENDERED", $"BatchSize={batch.Length} TotalVisibleCount={groupsCount + batch.Length}");
                        groupsCount += batch.Length;
                    }
                }

                await foreach (var group in _userSearchService.StreamGroupsPartialAsync(
                    _session.Context,
                    query,
                    50,
                    onTerminalSignal: null,
                    cancellationToken: searchToken))
                {
                    if (!IsCurrentSearch(searchGeneration))
                        return;

                    if (!firstGroupReceived)
                    {
                        LogSearchEvent("FIRST_RESULT_RECEIVED", "ResultType=Group");
                        firstGroupReceived = true;
                    }

                    if (!firstGroupShown)
                    {
                        var applied = await Dispatcher.UIThread.InvokeAsync(() =>
                        {
                            if (!IsCurrentSearch(searchGeneration))
                                return false;

                            GroupSearchResults.Add(group);
                            return true;
                        });

                        if (!applied)
                            return;

                        LogSearchEvent("FIRST_RESULT_RENDERED", "ResultType=Group");
                        groupsCount++;
                        firstGroupShown = true;
                    }
                    else
                    {
                        pendingGroups.Add(group);
                        if (pendingGroups.Count >= UiBatchSize)
                            await FlushPendingGroupsAsync();
                    }
                }

                await FlushPendingGroupsAsync();
                LogSearchEvent("STREAM_CONSUMPTION_COMPLETED", $"TotalVisibleResults={groupsCount}");

                if (!IsCurrentSearch(searchGeneration))
                    return;

                if (groupsCount == 0)
                {
                    var statusApplied = await SetStatusIfCurrentAsync("No groups found with that search term.");
                    if (statusApplied)
                        LogSearchEvent("UI_NO_RESULTS", "TotalVisibleResults=0");
                    return;
                }

                var foundStatusApplied = await SetStatusIfCurrentAsync($"Found {groupsCount} group{(groupsCount == 1 ? "" : "s")}." );
                if (foundStatusApplied)
                    LogSearchEvent("UI_SUCCESS", $"TotalVisibleResults={groupsCount}");
            }
        }
        catch (OperationCanceledException) when (searchToken.IsCancellationRequested)
        {
            LogSearchEvent("CANCELED");
            var visibleCountAtTermination = await GetVisibleCountIfCurrentAsync();
            var canceledApplied = await SetStatusIfCurrentAsync("Search canceled.");
            if (canceledApplied && visibleCountAtTermination.HasValue)
                LogSearchEvent("UI_CANCELED", $"VisibleCountAtTermination={visibleCountAtTermination.Value}");
        }
        catch (Exception ex)
        {
            LogSearchEvent("FAILED", $"ErrorType={ex.GetType().Name} Message='{ex.Message.Replace("'", "''")}'");
            var visibleCountAtTermination = await GetVisibleCountIfCurrentAsync();
            var failedApplied = await SetStatusIfCurrentAsync($"Search failed: {ex.Message}");
            if (failedApplied && visibleCountAtTermination.HasValue)
                LogSearchEvent("UI_FAILED", $"VisibleCountAtTermination={visibleCountAtTermination.Value}");
            System.Diagnostics.Debug.WriteLine(ex.ToString());
        }
        finally
        {
            totalSearchTimer.Stop();

            try
            {
                if (shouldLogFirstUserQuery &&
                    Interlocked.CompareExchange(ref _firstUserQueryLogged, 1, 0) == 0)
                {
                    var firstQueryLog =
                        $"[FIRST_USER_QUERY_UI] UTC={DateTime.UtcNow:O} Query='{query}' LatencyMs={totalSearchTimer.ElapsedMilliseconds} Results={resultCount}";

                    EnqueueTimingLog(firstQueryLog);
                    Debug.WriteLine(firstQueryLog);
                }
            }
            catch (Exception logEx)
            {
                Debug.WriteLine($"First-query logging failed: {logEx}");
            }
            finally
            {
                CompleteSearchOperation(searchGeneration, searchCts);
                searchCts.Dispose();
            }
        }
    }

    private (int Generation, CancellationTokenSource SearchCts) BeginSearchOperation()
    {
        CancellationTokenSource? previousCts;
        CancellationTokenSource currentCts;
        int generation;

        lock (_searchOperationGate)
        {
            previousCts = _activeSearchCancellation;
            currentCts = new CancellationTokenSource();
            _activeSearchCancellation = currentCts;
            generation = ++_activeSearchGeneration;
        }

        if (previousCts is not null)
            previousCts.Cancel();

        return (generation, currentCts);
    }

    private void CompleteSearchOperation(int generation, CancellationTokenSource ownedCts)
    {
        lock (_searchOperationGate)
        {
            if (_activeSearchGeneration == generation && ReferenceEquals(_activeSearchCancellation, ownedCts))
            {
                _activeSearchCancellation = null;
            }
        }
    }

    private bool IsCurrentSearch(int generation)
    {
        lock (_searchOperationGate)
        {
            return _activeSearchGeneration == generation;
        }
    }

    private static void EnqueueTimingLog(string line)
    {
        try
        {
            EnsureTimingLogWriterStarted();
            _ = TimingLogQueue.Writer.TryWrite(line);
        }
        catch
        {
            // Best-effort diagnostics only.
        }
    }

    private static void EnsureTimingLogWriterStarted()
    {
        if (Interlocked.CompareExchange(ref _timingLogWriterStarted, 1, 0) != 0)
            return;

        _ = Task.Run(async () =>
        {
            await foreach (var line in TimingLogQueue.Reader.ReadAllAsync())
            {
                try
                {
                    File.AppendAllText(TimingLogFilePath, line + Environment.NewLine);
                }
                catch
                {
                    // Best-effort diagnostics only.
                }
            }
        });
    }

    public void ClearSearchResults()
    {
        SearchResults.Clear();
        ComputerSearchResults.Clear();
        GroupSearchResults.Clear();
        SearchStatus = "";
    }

    public void SetSession(ConnectionSession session)
    {
        _session = session;
        Volatile.Write(ref _computerSearchWarmed, 0);
        IsDirectoryServicesReady = false;
        OnPropertyChanged(nameof(Domain));
        OnPropertyChanged(nameof(Username));
        SearchStatus = "🟠 Directory Services Initializing...";

        if (PostAuthWarmupState.IsWarmupCompleted)
        {
            IsDirectoryServicesReady = true;
            SearchStatus = "🟢 Directory Services Ready";
            return;
        }

        _warmupReadinessTimer?.Stop();
        _warmupReadinessTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };

        _warmupReadinessTimer.Tick += (_, _) =>
        {
            if (!PostAuthWarmupState.IsWarmupCompleted)
                return;

            _warmupReadinessTimer?.Stop();
            IsDirectoryServicesReady = true;
            SearchStatus = "🟢 Directory Services Ready";
        };

        _warmupReadinessTimer.Start();
    }
}
