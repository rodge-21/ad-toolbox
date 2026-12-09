namespace ADToolbox.Core.Models;

public class MicrosoftEntraPageResult<T>
{
    public List<T> Items { get; set; } = [];

    public string? NextLink { get; set; }
}
