namespace HaCtrl.Platform;

public sealed class SingleInstanceGuard : IDisposable
{
    public const string ShowMessageName = "HACtrl_v2_ShowPanel";
    private const string MutexName = @"Local\HACtrl_v2_SingleInstance";

    private readonly Mutex _mutex;
    public bool IsPrimaryInstance { get; }
    public uint ShowMessageId { get; }

    public SingleInstanceGuard()
    {
        ShowMessageId = NativeMethods.RegisterWindowMessageW(ShowMessageName);
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        IsPrimaryInstance = createdNew;
    }

    public void NotifyExistingInstance()
    {
        if (ShowMessageId != 0)
        {
            NativeMethods.PostMessageW(NativeMethods.HWND_BROADCAST, ShowMessageId, IntPtr.Zero, IntPtr.Zero);
        }
    }

    public void Dispose()
    {
        if (IsPrimaryInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { /* ignore */ }
        }
        _mutex.Dispose();
    }
}
