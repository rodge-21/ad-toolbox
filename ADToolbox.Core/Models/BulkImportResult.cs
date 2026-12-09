using System.Collections.Generic;

namespace ADToolbox.Core.Models;

public class BulkImportResult
{
    public int SuccessCount { get; set; }
    public int SkipCount { get; set; }
    public List<BulkImportCreatedCredential> CreatedCredentials { get; set; } = new();
}
