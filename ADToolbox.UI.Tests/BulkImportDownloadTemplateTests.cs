using System;
using System.IO;
using ADToolbox.UI.ViewModels;
using Xunit;

namespace ADToolbox.UI.Tests;

public class BulkImportDownloadTemplateTests
{
    [Fact]
    public void SaveTemplateToPath_WritesCsvToSelectedLocation()
    {
        string testDirectory = Path.Combine(
            Path.GetTempPath(),
            "ADToolboxTests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(testDirectory);

        try
        {
            string filePath = Path.Combine(
                testDirectory,
                "BulkImport_Template.csv");

            var vm = new BulkImportWindowViewModel();

            vm.SaveTemplateToPath(filePath);

            Assert.True(File.Exists(filePath));

            string content = File.ReadAllText(filePath);

            Assert.False(string.IsNullOrWhiteSpace(content));
        }
        finally
        {
            if (Directory.Exists(testDirectory))
            {
                Directory.Delete(testDirectory, true);
            }
        }
    }

    [Fact]
    public void SaveTemplateToPath_DoesNotWriteUntilCalled()
    {
        string testDirectory = Path.Combine(
            Path.GetTempPath(),
            "ADToolboxTests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(testDirectory);

        try
        {
            string filePath = Path.Combine(
                testDirectory,
                "BulkImport_Template.csv");

            var vm = new BulkImportWindowViewModel();

            Assert.False(File.Exists(filePath));

            vm.SaveTemplateToPath(filePath);

            Assert.True(File.Exists(filePath));
        }
        finally
        {
            if (Directory.Exists(testDirectory))
            {
                Directory.Delete(testDirectory, true);
            }
        }
    }
}