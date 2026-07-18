namespace QuickWheel.Services;

public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = @"Local\QuickWheel.SingleInstance.v2";
    private const string ShowSettingsEventName = @"Local\QuickWheel.ShowSettings.v2";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _showSettingsEvent;
    private readonly bool _ownsMutex;
    private RegisteredWaitHandle? _registeredWait;
    private bool _disposed;

    public bool IsFirstInstance => _ownsMutex;

    public event EventHandler? ShowSettingsRequested;

    public SingleInstanceService()
    {
        _mutex = new Mutex(true, MutexName, out var createdNew);
        _ownsMutex = createdNew;
        _showSettingsEvent = new EventWaitHandle(
            false,
            EventResetMode.AutoReset,
            ShowSettingsEventName);

        if (_ownsMutex)
        {
            _registeredWait = ThreadPool.RegisterWaitForSingleObject(
                _showSettingsEvent,
                (_, _) => ShowSettingsRequested?.Invoke(this, EventArgs.Empty),
                state: null,
                millisecondsTimeOutInterval: Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    public void SignalShowSettings()
    {
        _showSettingsEvent.Set();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _registeredWait?.Unregister(null);
        _showSettingsEvent.Dispose();

        if (_ownsMutex)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // The mutex was already released during shutdown.
            }
        }

        _mutex.Dispose();
    }
}
