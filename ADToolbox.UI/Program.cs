using Avalonia;
using System;
using System.IO;

namespace ADToolbox.UI;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // Set up logging to file
        var logFile = Path.Combine(Path.GetTempPath(), "adtoolbox_debug.log");
        try
        {
            var fileStream = new FileStream(
                logFile,
                FileMode.Create,
                FileAccess.Write,
                FileShare.Read);
            var streamWriter = new StreamWriter(fileStream) { AutoFlush = true };
            Console.SetOut(streamWriter);
            Console.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] ========== APP START ==========");
            Console.WriteLine($"Log file: {logFile}");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to set up file logging: {ex.Message}");
        }

        BuildAvaloniaApp()
            .StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
#if DEBUG
            .WithDeveloperTools()
#endif
            .WithInterFont()
            .LogToTrace();
}
