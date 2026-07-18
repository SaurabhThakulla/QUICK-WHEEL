using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using QuickWheel.Models;
using QuickWheel.Services;

namespace QuickWheel.Views;

public partial class WheelOverlayWindow : Window
{
    private readonly LauncherService _launcher;
    private QuickWheelConfig? _config;
    private ProfileDefinition? _profile;
    private int _wheelIndex;
    private bool _isVisible;
    private bool _testMode;
    private double? _diameterOverride;

    public bool IsOverlayOpen => _isVisible;

    public WheelOverlayWindow(LauncherService launcher)
    {
        InitializeComponent();
        _launcher = launcher;

        RadialWheel.SlotClicked += async _ =>
        {
            if (_config?.LaunchOnClick == true || _testMode)
            {
                await CommitSelectionAsync();
            }
        };
    }

    public void Open(QuickWheelConfig config, bool testMode = false)
    {
        if (_isVisible)
        {
            return;
        }

        _config = config;
        _testMode = testMode;
        _profile = config.CurrentProfile;
        if (_profile is null || _profile.Wheels.Count == 0)
        {
            return;
        }

        _wheelIndex = Math.Clamp(_wheelIndex, 0, _profile.Wheels.Count - 1);

        var bounds = MonitorService.GetMonitorUnderCursor();
        Left = bounds.Left;
        Top = bounds.Top;
        Width = Math.Max(640, bounds.Width);
        Height = Math.Max(480, bounds.Height);

        var availableDiameter = Math.Max(420, Math.Min(Width, Height) - 64);
        _diameterOverride = Math.Min(config.Appearance.WheelDiameter, availableDiameter);
        ApplyCurrentWheel();
        WindowState = WindowState.Normal;
        Topmost = true;

        // Clear any previous close animation before showing the window again.
        Backdrop.BeginAnimation(OpacityProperty, null);
        WheelHost.BeginAnimation(OpacityProperty, null);
        WheelScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, null);
        WheelScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
        Backdrop.Opacity = 0;
        WheelHost.Opacity = 0;
        WheelScale.ScaleX = 0.87;
        WheelScale.ScaleY = 0.87;

        _isVisible = true;
        Show();
        Activate();
        Focus();
        Keyboard.Focus(this);

        // Reassert topmost after Show so the wheel is never hidden behind the
        // Control Center or another normal desktop window.
        Topmost = false;
        Topmost = true;

        Backdrop.BeginAnimation(
            OpacityProperty,
            CreateAnimation(0, config.Appearance.Opacity, 0.16));
        WheelHost.BeginAnimation(
            OpacityProperty,
            CreateAnimation(0, 1, 0.14));
        WheelScale.BeginAnimation(
            System.Windows.Media.ScaleTransform.ScaleXProperty,
            CreateAnimation(0.87, 1, 0.17));
        WheelScale.BeginAnimation(
            System.Windows.Media.ScaleTransform.ScaleYProperty,
            CreateAnimation(0.87, 1, 0.17));
    }

    public async Task CommitSelectionAsync()
    {
        if (!_isVisible)
        {
            return;
        }

        var slot = RadialWheel.GetSelectedSlot();
        await CloseOverlayAsync();

        if (slot is not null && !slot.IsEmpty)
        {
            try
            {
                await _launcher.LaunchAsync(slot);
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    $"QuickWheel could not launch this item.\n\n{exception.Message}",
                    "Launch failed",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }
    }

    public Task CancelAsync() => CloseOverlayAsync();

    public void SelectFromController(double x, double y)
    {
        if (_isVisible)
        {
            RadialWheel.SetSelectionFromVector(x, y);
        }
    }

    public void SwitchWheel(int direction)
    {
        if (_profile is null || _profile.Wheels.Count <= 1)
        {
            return;
        }

        _wheelIndex = (_wheelIndex + direction + _profile.Wheels.Count) % _profile.Wheels.Count;
        ApplyCurrentWheel();
    }

    private void ApplyCurrentWheel()
    {
        if (_profile is null || _config is null)
        {
            return;
        }

        var wheel = _profile.Wheels[_wheelIndex];
        wheel.Normalize();
        RadialWheel.SetWheel(
            wheel,
            _config.Appearance,
            diameterOverride: _diameterOverride,
            wheelPosition: _wheelIndex + 1,
            wheelCount: _profile.Wheels.Count);
        HintText.Text = $"{_profile.Name}  •  {wheel.Name}  •  Scroll/Tab switches wheel";
    }

    private async Task CloseOverlayAsync()
    {
        if (!_isVisible)
        {
            return;
        }

        _isVisible = false;
        _testMode = false;

        Backdrop.BeginAnimation(
            OpacityProperty,
            CreateAnimation(Backdrop.Opacity, 0, 0.10));
        WheelHost.BeginAnimation(
            OpacityProperty,
            CreateAnimation(WheelHost.Opacity, 0, 0.09));
        WheelScale.BeginAnimation(
            System.Windows.Media.ScaleTransform.ScaleXProperty,
            CreateAnimation(1, 0.94, 0.10));
        WheelScale.BeginAnimation(
            System.Windows.Media.ScaleTransform.ScaleYProperty,
            CreateAnimation(1, 0.94, 0.10));

        await Task.Delay(105);
        Hide();
    }

    private void Window_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        SwitchWheel(e.Delta > 0 ? -1 : 1);
        e.Handled = true;
    }

    private async void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab)
        {
            SwitchWheel(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? -1 : 1);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            await CancelAsync();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && _config?.LaunchOnClick == true)
        {
            await CommitSelectionAsync();
            e.Handled = true;
        }
    }

    private static DoubleAnimation CreateAnimation(double from, double to, double seconds) =>
        new(from, to, TimeSpan.FromSeconds(seconds))
        {
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
}
