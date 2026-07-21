using System.Windows;
using System.Windows.Threading;
using System.Text;
using QuickWheel.Models;
using QuickWheel.Services;
using QuickWheel.Views;

namespace QuickWheel;

public partial class App : System.Windows.Application
{
    private readonly object _activationSync = new();

    private SingleInstanceService? _singleInstance;
    private ConfigService? _configService;
    private QuickWheelConfig? _config;
    private GlobalKeyboardHook? _keyboardHook;
    private TrayIconService? _trayIcon;
    private XInputControllerService? _controller;
    private ActiveApplicationProfileService? _profileSwitcher;
    private WheelOverlayWindow? _overlay;
    private SettingsWindow? _settings;
    private DispatcherTimer? _holdTimer;
    private bool _activationKeyDown;
    private bool _activationTriggered;
    private bool _isExiting;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += (_, args) =>
        {
            try
            {
                var logDirectory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickWheel", "Logs");
                Directory.CreateDirectory(logDirectory);
                var logPath = Path.Combine(logDirectory, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}.log");
                File.WriteAllText(logPath, args.Exception.ToString(), Encoding.UTF8);
            }
            catch { }

            MessageBox.Show(
                "QuickWheel encountered an unexpected problem. A diagnostic log was saved in the QuickWheel Logs folder.",
                "QuickWheel error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        var startsInBackground = e.Args.Any(argument =>
            argument.Equals("--background", StringComparison.OrdinalIgnoreCase));
        var explicitlyOpenSettings = e.Args.Any(argument =>
            argument.Equals("--settings", StringComparison.OrdinalIgnoreCase));

        _singleInstance = new SingleInstanceService();
        if (!_singleInstance.IsFirstInstance)
        {
            if (!startsInBackground || explicitlyOpenSettings)
            {
                _singleInstance.SignalShowSettings();
            }

            Shutdown();
            return;
        }

        _singleInstance.ShowSettingsRequested += (_, _) => Dispatcher.BeginInvoke(ShowSettings);

        _configService = new ConfigService();
        _config = _configService.Load();

        _holdTimer = new DispatcherTimer(DispatcherPriority.Input, Dispatcher);
        _holdTimer.Tick += HoldTimer_Tick;

        var pluginDirectory = Path.Combine(AppContext.BaseDirectory, "Plugins");
        var pluginHandlers = new PluginLoader().LoadHandlers(pluginDirectory);
        var launcher = new LauncherService(pluginHandlers);

        _overlay = new WheelOverlayWindow(launcher);
        _overlay.SelectionChanged += () =>
        {
            if (_config?.EnableControllerVibration == true)
            {
                _controller?.Pulse();
            }
        };

        _controller = new XInputControllerService();
        _controller.DirectionChanged += (_, direction) =>
            Dispatcher.BeginInvoke(() => _overlay?.SelectFromController(direction.X, direction.Y));
        _controller.WheelSwitchRequested += direction =>
            Dispatcher.BeginInvoke(() =>
            {
                if (_overlay?.IsOverlayOpen == true)
                {
                    _overlay.SwitchWheel(direction);
                }
            });
        _controller.ConfirmPressed += (_, _) =>
            Dispatcher.BeginInvoke(async () =>
            {
                if (_overlay?.IsOverlayOpen == true)
                {
                    await _overlay.CommitSelectionAsync();
                }
            });
        _controller.Start();

        _profileSwitcher = new ActiveApplicationProfileService(() => _config);
        _profileSwitcher.ProfileRequested += profileId =>
            Dispatcher.BeginInvoke(() =>
            {
                if (_config is not null &&
                    _config.Profiles.Any(profile => profile.Id == profileId))
                {
                    _config.CurrentProfileId = profileId;
                }
            });
        _profileSwitcher.Start();

        _keyboardHook = new GlobalKeyboardHook();
        _keyboardHook.KeyChanged += KeyboardHook_KeyChanged;
        _keyboardHook.Start();

        _trayIcon = new TrayIconService();
        _trayIcon.OpenSettingsRequested += (_, _) => Dispatcher.Invoke(ShowSettings);
        _trayIcon.ExitRequested += (_, _) => Dispatcher.Invoke(ExitApplication);

        // A normal double-click opens the control panel. Windows auto-start uses --background.
        if (!startsInBackground || explicitlyOpenSettings)
        {
            ShowSettings();
        }
    }

    private void KeyboardHook_KeyChanged(object? sender, HookKeyEventArgs e)
    {
        var config = _config;
        if (config is null || e.VirtualKey != config.ActivationVirtualKey)
        {
            return;
        }

        // The physical activation key is suppressed while we decide whether it
        // was a normal tap or a deliberate hold. Quick taps are replayed below.
        e.Handled = true;

        if (e.IsKeyDown)
        {
            lock (_activationSync)
            {
                // Ignore keyboard repeat messages while the key remains held.
                if (_activationKeyDown)
                {
                    return;
                }

                _activationKeyDown = true;
                _activationTriggered = false;
            }

            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_holdTimer is null || _config is null)
                {
                    return;
                }

                lock (_activationSync)
                {
                    if (!_activationKeyDown)
                    {
                        return;
                    }
                }

                _holdTimer.Stop();
                _holdTimer.Interval = TimeSpan.FromMilliseconds(
                    Math.Clamp(_config.ActivationHoldMilliseconds, 250, 5000));
                _holdTimer.Start();
            });
            return;
        }

        bool openedWheel;
        lock (_activationSync)
        {
            if (!_activationKeyDown)
            {
                return;
            }

            openedWheel = _activationTriggered;
            _activationKeyDown = false;
            _activationTriggered = false;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _holdTimer?.Stop());

        if (!openedWheel)
        {
            try
            {
                KeyboardInputSender.SendKeyPress(e.VirtualKey);
            }
            catch (Exception exception)
            {
                _trayIcon?.ShowBalloon("QuickWheel", exception.Message);
            }

            return;
        }

        Dispatcher.BeginInvoke(DispatcherPriority.Input, async () =>
        {
            if (_overlay is null || _config is null)
            {
                return;
            }

            if (_config.LaunchOnRelease)
            {
                await _overlay.CommitSelectionAsync();
            }
            else
            {
                await _overlay.CancelAsync();
            }
        });
    }

    private void HoldTimer_Tick(object? sender, EventArgs e)
    {
        _holdTimer?.Stop();

        QuickWheelConfig? config;
        lock (_activationSync)
        {
            if (!_activationKeyDown || _activationTriggered)
            {
                return;
            }

            _activationTriggered = true;
            config = _config;
        }

        if (config is null || _overlay is null)
        {
            return;
        }

        // This runs on the WPF dispatcher, avoiding the timing issue that could
        // leave the previous async hold task unable to show the overlay.
        _overlay.Open(config);
    }

    private void ShowSettings()
    {
        if (_configService is null || _config is null)
        {
            return;
        }

        if (_settings is null)
        {
            _settings = new SettingsWindow(_configService, _config);
            _settings.ConfigSaved += updated => _config = updated;
            _settings.TestWheelRequested += () =>
            {
                if (_overlay is not null && _config is not null)
                {
                    _overlay.Open(_config, true);
                }
            };
            _settings.Closed += (_, _) => _settings = null;
        }
        else
        {
            _settings.RefreshConfig(_config);
        }

        if (_settings.WindowState == WindowState.Minimized)
        {
            _settings.WindowState = WindowState.Normal;
        }

        _settings.Show();
        _settings.Activate();
        _settings.Topmost = true;
        _settings.Topmost = false;
        _settings.Focus();
    }

    private void ExitApplication()
    {
        if (_isExiting)
        {
            return;
        }

        _isExiting = true;
        _holdTimer?.Stop();
        _keyboardHook?.Dispose();
        _controller?.Dispose();
        _profileSwitcher?.Dispose();
        _trayIcon?.Dispose();
        _overlay?.Close();
        _settings?.Close();
        _singleInstance?.Dispose();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _holdTimer?.Stop();
        _keyboardHook?.Dispose();
        _controller?.Dispose();
        _profileSwitcher?.Dispose();
        _trayIcon?.Dispose();
        _singleInstance?.Dispose();
        base.OnExit(e);
    }
}
