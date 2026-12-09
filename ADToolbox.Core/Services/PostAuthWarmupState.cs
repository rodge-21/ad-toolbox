using System.Threading;

namespace ADToolbox.Core.Services;

public static class PostAuthWarmupState
{
    private static int _isRunning;
    private static int _isCompleted;

    public static bool IsWarmupCompleted => Volatile.Read(ref _isCompleted) == 1;

    public static void MarkWarmupBegin()
    {
        Volatile.Write(ref _isRunning, 1);
        Volatile.Write(ref _isCompleted, 0);
    }

    public static void MarkWarmupCompleted()
    {
        Volatile.Write(ref _isCompleted, 1);
        Volatile.Write(ref _isRunning, 0);
    }
}
