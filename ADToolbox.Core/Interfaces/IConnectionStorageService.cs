using ADToolbox.Core.Models;

namespace ADToolbox.Core.Interfaces;

public interface IConnectionStorageService
{
    Task<List<ConnectionProfile>> LoadAsync();

    Task SaveAsync(
        List<ConnectionProfile> profiles);
}