using System.Diagnostics;
using System.ComponentModel;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Text;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using QuickWheel.Models;
using QuickWheel.Services;

namespace QuickWheel.Views;

public partial class SettingsWindow : Window
{
    private readonly ConfigService _configService;
    private QuickWheelConfig _config;
    private bool _loading;
    private Point _dragStartPoint;
    private WheelSlot? _dragSourceSlot;
    private bool _capturingActivationKey;
    private int _pendingActivationVirtualKey;
    private readonly DispatcherTimer _autosaveTimer;
    private string _lastSnapshot = string.Empty;
    private string? _undoSnapshot;
    private bool _dirty;

    public event Action<QuickWheelConfig>? ConfigSaved;
    public event Action? TestWheelRequested;

    private ProfileDefinition? SelectedProfile => ProfilesList.SelectedItem as ProfileDefinition;
    private WheelDefinition? SelectedWheel => WheelsList.SelectedItem as WheelDefinition;

    public SettingsWindow(ConfigService configService, QuickWheelConfig config)
    {
        InitializeComponent();
        _configService = configService;
        _config = config;
        _lastSnapshot = CreateSnapshot(_config);
        _autosaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
        _autosaveTimer.Tick += AutosaveTimer_Tick;
        Closing += SettingsWindow_Closing;

        var workArea = SystemParameters.WorkArea;
        MaxWidth = workArea.Width;
        MaxHeight = workArea.Height;
        Width = Math.Min(Width, Math.Max(MinWidth, workArea.Width - 20));
        Height = Math.Min(Height, Math.Max(MinHeight, workArea.Height - 20));

        LoadConfigIntoUi();
        WheelPreview.PointerDiagnosticsChanged += text => PreviewDiagnosticsText.Text = text;

        if (!_config.HasCompletedOnboarding)
        {
            Dispatcher.BeginInvoke(() =>
            {
                MessageBox.Show(
                    "Welcome to QuickWheel!\n\n1. Add an app, folder, website, or file.\n2. Click Try Wheel.\n3. Hold your activation key and point in any direction.\n4. Press Esc or click CANCEL to close without launching.",
                    "QuickWheel quick start",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                _config.HasCompletedOnboarding = true;
                _configService.Save(_config);
                _lastSnapshot = CreateSnapshot(_config);
            });
        }
    }

    public void RefreshConfig(QuickWheelConfig config)
    {
        _config = config;
        LoadConfigIntoUi();
    }

    private void LoadConfigIntoUi()
    {
        _loading = true;

        ProfilesList.ItemsSource = null;
        ProfilesList.ItemsSource = _config.Profiles;
        ProfilesList.SelectedItem = _config.CurrentProfile;
        ProfileNameText.Text = _config.CurrentProfile?.Name ?? string.Empty;

        _pendingActivationVirtualKey = _config.ActivationVirtualKey;
        var activationKey = GetKeyDisplayName(_pendingActivationVirtualKey);
        ActivationKeyText.Text = activationKey;
        ActivationKeyBannerText.Text = activationKey;
        ChangeActivationKeyButton.Content = "Change key";
        ActivationKeyHintText.Text = "Choose any letter, number, function key, Space, or navigation key.";
        _capturingActivationKey = false;
        HoldDelayText.Text = _config.ActivationHoldMilliseconds.ToString();
        HoldDelayBannerText.Text = FormatHoldDelay(_config.ActivationHoldMilliseconds);
        WheelSizeSlider.Value = _config.Appearance.WheelDiameter;
        OpacitySlider.Value = _config.Appearance.Opacity;
        BlurSlider.Value = _config.Appearance.BlurIntensity;
        DeadZoneSlider.Value = _config.Appearance.CenterDeadZone;
        TextScaleSlider.Value = _config.Appearance.TextScale;
        IconScaleSlider.Value = _config.Appearance.IconScale;
        ShowCursorGuideCheck.IsChecked = _config.Appearance.ShowCursorGuide;
        PlaySelectionSoundCheck.IsChecked = _config.PlaySelectionSound;
        ControllerVibrationCheck.IsChecked = _config.EnableControllerVibration;
        ReduceMotionCheck.IsChecked = _config.Appearance.ReduceMotion;
        HighContrastCheck.IsChecked = _config.Appearance.HighContrast;
        ColorBlindFriendlyCheck.IsChecked = _config.Appearance.ColorBlindFriendly;
        AccentColorText.Text = _config.Appearance.AccentColor;
        LaunchOnReleaseCheck.IsChecked = _config.LaunchOnRelease;
        LaunchOnClickCheck.IsChecked = _config.LaunchOnClick;
        AutoStartCheck.IsChecked = _config.AutoStart;
        SelectComboItem(ThemeCombo, _config.Appearance.Theme);

        _loading = false;
        RefreshWheels();
    }

    private void RefreshWheels(string? selectedWheelId = null)
    {
        _loading = true;
        var wheels = SelectedProfile?.Wheels;
        WheelsList.ItemsSource = null;
        WheelsList.ItemsSource = wheels;

        if (wheels is not null && wheels.Count > 0)
        {
            WheelsList.SelectedItem = !string.IsNullOrWhiteSpace(selectedWheelId)
                ? wheels.FirstOrDefault(wheel => wheel.Id == selectedWheelId) ?? wheels[0]
                : wheels[0];
        }
        else
        {
            WheelsList.SelectedIndex = -1;
        }

        _loading = false;
        RefreshWheelEditor();
    }

    private void RefreshWheelEditor()
    {
        _loading = true;
        var wheel = SelectedWheel;

        WheelNameText.Text = wheel?.Name ?? string.Empty;
        SlotsItems.ItemsSource = null;
        OuterSlotsItems.ItemsSource = null;

        if (wheel is not null)
        {
            wheel.Normalize();
            SlotsItems.ItemsSource = wheel.Slots;
            OuterSlotsItems.ItemsSource = wheel.OuterSlots;
            SelectComboItem(SlotCountCombo, wheel.SlotCount.ToString());
            SelectComboItem(OuterSlotCountCombo, wheel.OuterSlotCount.ToString());
            ShowOuterRingCheck.IsChecked = wheel.ShowOuterRing;
            OuterSlotsItems.IsEnabled = wheel.ShowOuterRing;
            OuterSlotsItems.Opacity = wheel.ShowOuterRing ? 1 : 0.45;
            OuterDropZone.IsEnabled = wheel.ShowOuterRing;
            OuterDropZone.Opacity = wheel.ShowOuterRing ? 1 : 0.45;
        }

        _loading = false;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        var wheel = SelectedWheel;
        if (wheel is null)
        {
            return;
        }

        var appearance = new AppearanceSettings
        {
            WheelDiameter = 320,
            Opacity = OpacitySlider.Value > 0 ? OpacitySlider.Value : _config.Appearance.Opacity,
            BlurIntensity = BlurSlider.Value,
            CenterDeadZone = DeadZoneSlider.Value > 0 ? DeadZoneSlider.Value : _config.Appearance.CenterDeadZone,
            TextScale = TextScaleSlider.Value > 0 ? TextScaleSlider.Value : _config.Appearance.TextScale,
            IconScale = IconScaleSlider.Value > 0 ? IconScaleSlider.Value : _config.Appearance.IconScale,
            ShowCursorGuide = ShowCursorGuideCheck.IsChecked == true,
            ReduceMotion = ReduceMotionCheck.IsChecked == true,
            HighContrast = HighContrastCheck.IsChecked == true,
            ColorBlindFriendly = ColorBlindFriendlyCheck.IsChecked == true,
            AccentColor = string.IsNullOrWhiteSpace(AccentColorText.Text)
                ? _config.Appearance.AccentColor
                : AccentColorText.Text.Trim(),
            Theme = GetComboText(ThemeCombo, _config.Appearance.Theme)
        };

        WheelPreview.SetWheel(wheel, appearance, 360);
    }

    private void ProfilesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || SelectedProfile is null)
        {
            return;
        }

        _config.CurrentProfileId = SelectedProfile.Id;
        _loading = true;
        ProfileNameText.Text = SelectedProfile.Name;
        _loading = false;
        RefreshWheels();
    }

    private void ProfileNameText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || SelectedProfile is null)
        {
            return;
        }

        var name = ProfileNameText.Text.Trim();
        if (!string.IsNullOrWhiteSpace(name))
        {
            SelectedProfile.Name = name;
            ProfilesList.Items.Refresh();
            MarkDirty();
        }
    }

    private void WheelsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_loading)
        {
            RefreshWheelEditor();
        }
    }

    private void AddProfile_Click(object sender, RoutedEventArgs e)
    {
        var profile = new ProfileDefinition
        {
            Name = $"Profile {_config.Profiles.Count + 1}",
            Wheels = [WheelDefinition.Create(Guid.NewGuid().ToString("N"), "Main Wheel", 8)]
        };

        _config.Profiles.Add(profile);
        ProfilesList.Items.Refresh();
        ProfilesList.SelectedItem = profile;
        MarkDirty();
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is null || _config.Profiles.Count <= 1)
        {
            return;
        }

        var result = MessageBox.Show(
            $"Delete the profile '{SelectedProfile.Name}'?",
            "Delete profile",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        _config.Profiles.Remove(SelectedProfile);
        _config.CurrentProfileId = _config.Profiles[0].Id;
        LoadConfigIntoUi();
        MarkDirty();
    }

    private void AddWheel_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is null)
        {
            return;
        }

        var wheel = WheelDefinition.Create(
            Guid.NewGuid().ToString("N"),
            $"Wheel {SelectedProfile.Wheels.Count + 1}",
            8);

        SelectedProfile.Wheels.Add(wheel);
        RefreshWheels(wheel.Id);
        MarkDirty();
    }

    private void DuplicateWheel_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is null || SelectedWheel is null)
        {
            return;
        }

        var copy = CloneWheel(SelectedWheel);
        copy.Name = $"{SelectedWheel.Name} Copy";
        SelectedProfile.Wheels.Add(copy);
        RefreshWheels(copy.Id);
        MarkDirty();
    }

    private void DeleteWheel_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedProfile is null ||
            SelectedWheel is null ||
            SelectedProfile.Wheels.Count <= 1)
        {
            return;
        }

        var result = MessageBox.Show(
            $"Delete the wheel '{SelectedWheel.Name}'?",
            "Delete wheel",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        SelectedProfile.Wheels.Remove(SelectedWheel);
        RefreshWheels();
        MarkDirty();
    }

    private void WheelNameText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_loading || SelectedWheel is null)
        {
            return;
        }

        SelectedWheel.Name = WheelNameText.Text.Trim();
        WheelsList.Items.Refresh();
        RefreshPreview();
        MarkDirty();
    }

    private void SlotCountCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading ||
            SelectedWheel is null ||
            SlotCountCombo.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        if (int.TryParse(item.Content?.ToString(), out var count))
        {
            SelectedWheel.Resize(count);
            RefreshWheelEditor();
            MarkDirty();
        }
    }

    private void OuterSlotCountCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading ||
            SelectedWheel is null ||
            OuterSlotCountCombo.SelectedItem is not ComboBoxItem item)
        {
            return;
        }

        if (int.TryParse(item.Content?.ToString(), out var count))
        {
            SelectedWheel.ResizeOuter(count);
            RefreshWheelEditor();
            MarkDirty();
        }
    }

    private void ShowOuterRingCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || SelectedWheel is null)
        {
            return;
        }

        SelectedWheel.ShowOuterRing = ShowOuterRingCheck.IsChecked == true;
        OuterSlotsItems.IsEnabled = SelectedWheel.ShowOuterRing;
        OuterSlotsItems.Opacity = SelectedWheel.ShowOuterRing ? 1 : 0.45;
        OuterDropZone.IsEnabled = SelectedWheel.ShowOuterRing;
        OuterDropZone.Opacity = SelectedWheel.ShowOuterRing ? 1 : 0.45;
        RefreshPreview();
        MarkDirty();
    }

    private void QuickAddApplication_Click(object sender, RoutedEventArgs e) =>
        QuickAddApplication(SlotRing.Main);

    private void AddInstalledApplication_Click(object sender, RoutedEventArgs e)
    {
        var slot = GetAvailableSlot(SlotRing.Main);
        if (slot is null)
        {
            return;
        }

        var picker = new InstalledAppsWindow { Owner = this };
        if (picker.ShowDialog() == true && !string.IsNullOrWhiteSpace(picker.SelectedPath))
        {
            AssignPath(slot, picker.SelectedPath, LaunchType.Shortcut);
            RefreshSlotsAndPreview();
        }
    }

    private void QuickAddFolder_Click(object sender, RoutedEventArgs e) =>
        QuickAddFolder(SlotRing.Main);

    private void QuickAddWebsite_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Url, SlotRing.Main);

    private void QuickAddShortcut_Click(object sender, RoutedEventArgs e) =>
        QuickAddShortcut(SlotRing.Main);

    private void QuickAddCommand_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Command, SlotRing.Main);

    private void QuickAddSteam_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Steam, SlotRing.Main);

    private void QuickAddOuterApplication_Click(object sender, RoutedEventArgs e) =>
        QuickAddApplication(SlotRing.Outer);

    private void QuickAddOuterFolder_Click(object sender, RoutedEventArgs e) =>
        QuickAddFolder(SlotRing.Outer);

    private void QuickAddOuterWebsite_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Url, SlotRing.Outer);

    private void QuickAddOuterShortcut_Click(object sender, RoutedEventArgs e) =>
        QuickAddShortcut(SlotRing.Outer);

    private void QuickAddOuterCommand_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Command, SlotRing.Outer);

    private void QuickAddOuterSteam_Click(object sender, RoutedEventArgs e) =>
        EditAvailableSlot(LaunchType.Steam, SlotRing.Outer);

    private void QuickAddApplication(SlotRing ring)
    {
        var slot = GetAvailableSlot(ring);
        if (slot is not null)
        {
            ChooseApplication(slot);
        }
    }

    private void QuickAddFolder(SlotRing ring)
    {
        var slot = GetAvailableSlot(ring);
        if (slot is not null)
        {
            ChooseFolder(slot);
        }
    }

    private void QuickAddShortcut(SlotRing ring)
    {
        var slot = GetAvailableSlot(ring);
        if (slot is not null)
        {
            ChooseShortcutOrFile(slot);
        }
    }

    private void ChooseApplication_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            ChooseApplication(slot);
        }
    }

    private void ChooseFolder_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            ChooseFolder(slot);
        }
    }

    private void ChooseWebsite_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            OpenSlotEditor(slot, LaunchType.Url);
        }
    }

    private void ChooseShortcut_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            ChooseShortcutOrFile(slot);
        }
    }

    private void ChooseCommand_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            OpenSlotEditor(slot, LaunchType.Command);
        }
    }

    private void ChooseApplication(WheelSlot slot)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a Windows application",
            Filter = "Applications|*.exe|All files|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            AssignPath(slot, dialog.FileName, LaunchType.Application);
            RefreshSlotsAndPreview();
        }
    }

    private void ChooseFolder(WheelSlot slot)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a folder",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            AssignPath(slot, dialog.FolderName, LaunchType.Folder);
            RefreshSlotsAndPreview();
        }
    }

    private void ChooseShortcutOrFile(WheelSlot slot)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a shortcut or file",
            Filter = "Shortcuts and files|*.lnk;*.url;*.bat;*.cmd;*.ps1;*.*|All files|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            AssignPath(slot, dialog.FileName);
            RefreshSlotsAndPreview();
        }
    }

    private void EditAvailableSlot(LaunchType launchType, SlotRing ring)
    {
        var slot = GetAvailableSlot(ring);
        if (slot is not null)
        {
            OpenSlotEditor(slot, launchType);
        }
    }

    private WheelSlot? GetAvailableSlot(SlotRing ring)
    {
        var wheel = SelectedWheel;
        if (wheel is null)
        {
            return null;
        }

        var slots = ring == SlotRing.Main ? wheel.Slots : wheel.OuterSlots;
        var slot = slots.FirstOrDefault(candidate => candidate.IsEmpty);
        if (slot is not null)
        {
            return slot;
        }

        MessageBox.Show(
            ring == SlotRing.Main
                ? "The main wheel has no empty slots. Clear a slot or increase the slot count first."
                : "The outer utility ring has no empty slots. Clear a utility slot or increase its slot count first.",
            "No empty slot",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
        return null;
    }

    private void EditSlot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            OpenSlotEditor(slot, null);
        }
    }

    private void OpenSlotEditor(WheelSlot slot, LaunchType? initialType)
    {
        var editor = new SlotEditorWindow(slot, initialType) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            RefreshSlotsAndPreview();
        }
    }

    private void ClearSlot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WheelSlot slot })
        {
            slot.Clear();
            RefreshSlotsAndPreview();
        }
    }

    private void DuplicateSlot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: WheelSlot source } || SelectedWheel is null || source.IsEmpty)
        {
            return;
        }

        var destination = SelectedWheel.Slots.FirstOrDefault(slot => slot.IsEmpty);
        if (destination is null)
        {
            MessageBox.Show("Add another wheel slot or clear one before copying this item.", "No empty slot",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        CopySlot(source, destination);
        RefreshSlotsAndPreview();
    }

    private void Slot_DragOver(object sender, DragEventArgs e)
    {
        if (sender is Border { Tag: WheelSlot destination } &&
            e.Data.GetDataPresent("QuickWheelSlotId") &&
            _dragSourceSlot?.Ring == destination.Ring)
        {
            e.Effects = DragDropEffects.Move;
        }
        else
        {
            e.Effects = CanAcceptDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        }

        e.Handled = true;
    }

    private void Slot_Drop(object sender, DragEventArgs e)
    {
        if (sender is Border { Tag: WheelSlot slot })
        {
            if (TryMoveSlot(slot, e.Data) || TryAssignDroppedData(slot, e.Data))
            {
                RefreshSlotsAndPreview();
            }
        }

        e.Handled = true;
    }

    private void GlobalDropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = CanAcceptDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void GlobalDropZone_Drop(object sender, DragEventArgs e)
    {
        var slot = GetAvailableSlot(SlotRing.Main);
        if (slot is not null && TryAssignDroppedData(slot, e.Data))
        {
            RefreshSlotsAndPreview();
        }

        e.Handled = true;
    }

    private void OuterDropZone_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = CanAcceptDrop(e.Data) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OuterDropZone_Drop(object sender, DragEventArgs e)
    {
        var slot = GetAvailableSlot(SlotRing.Outer);
        if (slot is not null && TryAssignDroppedData(slot, e.Data))
        {
            RefreshSlotsAndPreview();
        }

        e.Handled = true;
    }

    private void Slot_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStartPoint = e.GetPosition(this);
        _dragSourceSlot = (sender as Border)?.Tag as WheelSlot;
    }

    private void Slot_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragSourceSlot is null)
        {
            return;
        }

        var current = e.GetPosition(this);
        if (Math.Abs(current.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(current.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        var data = new DataObject("QuickWheelSlotId", _dragSourceSlot.Id);
        DragDrop.DoDragDrop((DependencyObject)sender, data, DragDropEffects.Move);
        _dragSourceSlot = null;
    }

    private bool TryMoveSlot(WheelSlot destination, IDataObject data)
    {
        if (!data.GetDataPresent("QuickWheelSlotId") || _dragSourceSlot is null)
        {
            return false;
        }

        if (_dragSourceSlot.Ring != destination.Ring || ReferenceEquals(_dragSourceSlot, destination))
        {
            return false;
        }

        var wheel = SelectedWheel;
        if (wheel is null)
        {
            return false;
        }

        var slots = destination.Ring == SlotRing.Main ? wheel.Slots : wheel.OuterSlots;
        var sourceIndex = slots.IndexOf(_dragSourceSlot);
        var destinationIndex = slots.IndexOf(destination);
        if (sourceIndex < 0 || destinationIndex < 0)
        {
            return false;
        }

        (slots[sourceIndex], slots[destinationIndex]) = (slots[destinationIndex], slots[sourceIndex]);
        wheel.Normalize();
        return true;
    }

    private static bool CanAcceptDrop(IDataObject data) =>
        data.GetDataPresent(DataFormats.FileDrop) ||
        data.GetDataPresent(DataFormats.UnicodeText) ||
        data.GetDataPresent(DataFormats.Text) ||
        data.GetDataPresent("UniformResourceLocatorW") ||
        data.GetDataPresent("UniformResourceLocator");

    private static bool TryAssignDroppedData(WheelSlot slot, IDataObject data)
    {
        if (data.GetData(DataFormats.FileDrop) is string[] paths && paths.Length > 0)
        {
            AssignPath(slot, paths[0]);
            return true;
        }

        var text = GetDroppedText(data);
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        text = text.Trim().Trim('\0');
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) &&
            text.StartsWith("www.", StringComparison.OrdinalIgnoreCase))
        {
            Uri.TryCreate($"https://{text}", UriKind.Absolute, out uri);
        }

        if (uri is null || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return false;
        }

        slot.Target = uri.AbsoluteUri;
        slot.DisplayName = uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase);
        slot.LaunchType = LaunchType.Url;
        slot.Arguments = string.Empty;
        slot.WorkingDirectory = string.Empty;
        return true;
    }

    private static string? GetDroppedText(IDataObject data)
    {
        foreach (var format in new[]
                 {
                     "UniformResourceLocatorW",
                     "UniformResourceLocator",
                     DataFormats.UnicodeText,
                     DataFormats.Text
                 })
        {
            if (!data.GetDataPresent(format))
            {
                continue;
            }

            var value = data.GetData(format);
            if (value is string text)
            {
                return text;
            }

            if (value is MemoryStream stream)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, true, 1024, true);
                return reader.ReadToEnd();
            }
        }

        return null;
    }

    private static void AssignPath(WheelSlot slot, string path, LaunchType? forcedType = null)
    {
        path = Environment.ExpandEnvironmentVariables(path);

        if (Path.GetExtension(path).Equals(".url", StringComparison.OrdinalIgnoreCase))
        {
            var url = ReadInternetShortcut(path);
            if (!string.IsNullOrWhiteSpace(url))
            {
                slot.Target = url;
                slot.DisplayName = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    ? uri.Host.Replace("www.", string.Empty, StringComparison.OrdinalIgnoreCase)
                    : Path.GetFileNameWithoutExtension(path);
                slot.LaunchType = LaunchType.Url;
                slot.IconPath = string.Empty;
                return;
            }
        }

        slot.Target = path;
        slot.DisplayName = Directory.Exists(path)
            ? new DirectoryInfo(path).Name
            : Path.GetFileNameWithoutExtension(path);

        slot.LaunchType = forcedType ?? (Directory.Exists(path)
            ? LaunchType.Folder
            : Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".exe" => LaunchType.Application,
                ".lnk" => LaunchType.Shortcut,
                ".bat" or ".cmd" or ".ps1" => LaunchType.Command,
                _ => LaunchType.File
            });
        slot.Arguments = string.Empty;
        slot.WorkingDirectory = string.Empty;
    }

    private static string? ReadInternetShortcut(string path)
    {
        try
        {
            return File.ReadLines(path)
                .FirstOrDefault(line => line.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))?
                .Substring(4)
                .Trim();
        }
        catch
        {
            return null;
        }
    }

    private void RefreshSlotsAndPreview()
    {
        SelectedWheel?.Normalize();
        SlotsItems.Items.Refresh();
        OuterSlotsItems.Items.Refresh();
        RefreshPreview();
        MarkDirty();
    }

    private void ChangeActivationKey_Click(object sender, RoutedEventArgs e)
    {
        if (_capturingActivationKey)
        {
            CancelActivationKeyCapture();
            return;
        }

        _capturingActivationKey = true;
        ActivationKeyText.Text = "Press a key...";
        ActivationKeyHintText.Text = "Press the new activation key now. Press Esc to cancel.";
        ChangeActivationKeyButton.Content = "Cancel";
        ActivationKeyText.Focus();
        Keyboard.Focus(ActivationKeyText);
    }

    private void ActivationKeyText_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!_capturingActivationKey)
        {
            return;
        }

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        e.Handled = true;

        if (key == Key.Escape)
        {
            CancelActivationKeyCapture();
            return;
        }

        if (key is Key.None or
            Key.LeftShift or Key.RightShift or
            Key.LeftCtrl or Key.RightCtrl or
            Key.LeftAlt or Key.RightAlt or
            Key.LWin or Key.RWin)
        {
            ActivationKeyHintText.Text = "Modifier keys cannot be used alone. Press another key, or Esc to cancel.";
            return;
        }

        var virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey <= 0)
        {
            ActivationKeyHintText.Text = "That key is not supported. Press another key, or Esc to cancel.";
            return;
        }

        _pendingActivationVirtualKey = virtualKey;
        var displayName = GetKeyDisplayName(virtualKey);
        ActivationKeyText.Text = displayName;
        ActivationKeyBannerText.Text = displayName;
        ActivationKeyHintText.Text = "New key selected. Click Save Changes to apply it immediately.";
        ChangeActivationKeyButton.Content = "Change key";
        _capturingActivationKey = false;
    }

    private void CancelActivationKeyCapture()
    {
        _capturingActivationKey = false;
        var displayName = GetKeyDisplayName(_pendingActivationVirtualKey);
        ActivationKeyText.Text = displayName;
        ActivationKeyBannerText.Text = displayName;
        ActivationKeyHintText.Text = "Choose any letter, number, function key, Space, or navigation key.";
        ChangeActivationKeyButton.Content = "Change key";
    }

    private static string GetKeyDisplayName(int virtualKey)
    {
        var key = KeyInterop.KeyFromVirtualKey(virtualKey);
        return key switch
        {
            Key.Space => "Space",
            Key.Return => "Enter",
            Key.Back => "Backspace",
            Key.Next => "Page Down",
            Key.Prior => "Page Up",
            _ => key.ToString()
        };
    }

    private void HoldDelayText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (int.TryParse(HoldDelayText.Text.Trim(), out var milliseconds))
        {
            HoldDelayBannerText.Text = FormatHoldDelay(milliseconds);
            MarkDirty();
        }
    }

    private static string FormatHoldDelay(int milliseconds) =>
        $"{milliseconds / 1000d:0.#}s";

    private void Appearance_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_loading && IsInitialized)
        {
            RefreshPreview();
            MarkDirty();
        }
    }

    private void AccentColorText_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_loading && IsInitialized)
        {
            RefreshPreview();
            MarkDirty();
        }
    }

    private void SettingsControl_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading)
        {
            RefreshPreview();
            MarkDirty();
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_capturingActivationKey)
        {
            MessageBox.Show(
                "Press a new activation key, or press Esc to cancel key selection.",
                "Choose activation key",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            ActivationKeyText.Focus();
            return;
        }

        if (_pendingActivationVirtualKey > 0)
        {
            _config.ActivationVirtualKey = _pendingActivationVirtualKey;
        }

        if (!int.TryParse(HoldDelayText.Text.Trim(), out var holdMilliseconds) ||
            holdMilliseconds is < 250 or > 5000)
        {
            MessageBox.Show(
                "Hold delay must be between 250 and 5000 milliseconds.",
                "Invalid hold delay",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            HoldDelayText.Focus();
            HoldDelayText.SelectAll();
            return;
        }

        var accent = AccentColorText.Text.Trim();
        if (!IsValidColor(accent))
        {
            MessageBox.Show(
                "Enter a valid accent color such as #3D7BFF.",
                "Invalid accent color",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            AccentColorText.Focus();
            AccentColorText.SelectAll();
            return;
        }

        _config.ActivationHoldMilliseconds = holdMilliseconds;
        _config.Appearance.WheelDiameter = WheelSizeSlider.Value;
        _config.Appearance.Opacity = OpacitySlider.Value;
        _config.Appearance.BlurIntensity = BlurSlider.Value;
        _config.Appearance.CenterDeadZone = DeadZoneSlider.Value;
        _config.Appearance.TextScale = TextScaleSlider.Value;
        _config.Appearance.IconScale = IconScaleSlider.Value;
        _config.Appearance.ShowCursorGuide = ShowCursorGuideCheck.IsChecked == true;
        _config.Appearance.ReduceMotion = ReduceMotionCheck.IsChecked == true;
        _config.Appearance.HighContrast = HighContrastCheck.IsChecked == true;
        _config.Appearance.ColorBlindFriendly = ColorBlindFriendlyCheck.IsChecked == true;
        _config.PlaySelectionSound = PlaySelectionSoundCheck.IsChecked == true;
        _config.EnableControllerVibration = ControllerVibrationCheck.IsChecked == true;
        _config.Appearance.AccentColor = accent;
        _config.Appearance.Theme = GetComboText(ThemeCombo, "Dark");
        _config.LaunchOnRelease = LaunchOnReleaseCheck.IsChecked == true;
        _config.LaunchOnClick = LaunchOnClickCheck.IsChecked == true;
        _config.AutoStart = AutoStartCheck.IsChecked == true;

        try
        {
            AutoStartService.SetEnabled(_config.AutoStart);
            _configService.Save(_config);
            ConfigSaved?.Invoke(_config);
            SaveStatusText.Text = "Saved — changes are active now";
            SaveStatusText.Foreground = new SolidColorBrush(Color.FromRgb(72, 209, 122));
            SaveButton.Content = "Saved";
            _undoSnapshot = _lastSnapshot;
            _lastSnapshot = CreateSnapshot(_config);
            _dirty = false;
            _autosaveTimer.Stop();
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                exception.Message,
                "Could not save settings",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private static bool IsValidColor(string value)
    {
        try
        {
            _ = (Color)ColorConverter.ConvertFromString(value);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void TestWheel_Click(object sender, RoutedEventArgs e) =>
        TestWheelRequested?.Invoke();

    private void OpenConfigFolder_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_configService.ConfigDirectory);
        Process.Start(
            new ProcessStartInfo(_configService.ConfigDirectory)
            {
                UseShellExecute = true
            });
    }

    private void ExportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Export QuickWheel configuration",
            Filter = "QuickWheel configuration|*.json",
            FileName = $"quickwheel-backup-{DateTime.Now:yyyyMMdd}.json"
        };
        if (dialog.ShowDialog(this) == true)
        {
            _configService.Export(_config, dialog.FileName);
            SaveStatusText.Text = "Configuration exported";
        }
    }

    private void ImportConfig_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import QuickWheel configuration",
            Filter = "QuickWheel configuration|*.json|All files|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true)
        {
            return;
        }

        try
        {
            _undoSnapshot = CreateSnapshot(_config);
            _config = _configService.Import(dialog.FileName);
            _configService.Save(_config);
            ConfigSaved?.Invoke(_config);
            LoadConfigIntoUi();
            _lastSnapshot = CreateSnapshot(_config);
            _dirty = false;
            SaveStatusText.Text = "Configuration imported";
        }
        catch (Exception exception)
        {
            MessageBox.Show(exception.Message, "Could not import configuration",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_undoSnapshot))
        {
            SaveStatusText.Text = "Nothing to undo yet";
            return;
        }

        var restored = JsonSerializer.Deserialize<QuickWheelConfig>(_undoSnapshot);
        if (restored is null)
        {
            return;
        }

        var current = CreateSnapshot(_config);
        restored.Normalize();
        _config = restored;
        _undoSnapshot = current;
        _configService.Save(_config);
        ConfigSaved?.Invoke(_config);
        LoadConfigIntoUi();
        _lastSnapshot = CreateSnapshot(_config);
        _dirty = false;
        SaveStatusText.Text = "Previous configuration restored";
    }

    private void MarkDirty()
    {
        if (_loading || !IsInitialized)
        {
            return;
        }

        _dirty = true;
        SaveButton.Content = "Save Changes";
        SaveStatusText.Text = "Unsaved changes — autosaving...";
        SaveStatusText.Foreground = (Brush)FindResource("TextSecondaryBrush");
        _autosaveTimer.Stop();
        _autosaveTimer.Start();
    }

    private void AutosaveTimer_Tick(object? sender, EventArgs e)
    {
        _autosaveTimer.Stop();
        if (!_dirty || !TryApplyUiValues())
        {
            return;
        }

        try
        {
            _undoSnapshot = _lastSnapshot;
            _configService.Save(_config);
            ConfigSaved?.Invoke(_config);
            _lastSnapshot = CreateSnapshot(_config);
            _dirty = false;
            SaveStatusText.Text = "Autosaved";
            SaveStatusText.Foreground = new SolidColorBrush(Color.FromRgb(72, 209, 122));
        }
        catch
        {
            SaveStatusText.Text = "Autosave failed — use Save Changes";
        }
    }

    private bool TryApplyUiValues()
    {
        if (!int.TryParse(HoldDelayText.Text.Trim(), out var holdMilliseconds) ||
            holdMilliseconds is < 250 or > 5000 ||
            !IsValidColor(AccentColorText.Text.Trim()))
        {
            return false;
        }

        _config.ActivationVirtualKey = _pendingActivationVirtualKey;
        _config.ActivationHoldMilliseconds = holdMilliseconds;
        _config.Appearance.WheelDiameter = WheelSizeSlider.Value;
        _config.Appearance.Opacity = OpacitySlider.Value;
        _config.Appearance.BlurIntensity = BlurSlider.Value;
        _config.Appearance.CenterDeadZone = DeadZoneSlider.Value;
        _config.Appearance.TextScale = TextScaleSlider.Value;
        _config.Appearance.IconScale = IconScaleSlider.Value;
        _config.Appearance.AccentColor = AccentColorText.Text.Trim();
        _config.Appearance.Theme = GetComboText(ThemeCombo, "Dark");
        _config.Appearance.ShowCursorGuide = ShowCursorGuideCheck.IsChecked == true;
        _config.Appearance.ReduceMotion = ReduceMotionCheck.IsChecked == true;
        _config.Appearance.HighContrast = HighContrastCheck.IsChecked == true;
        _config.Appearance.ColorBlindFriendly = ColorBlindFriendlyCheck.IsChecked == true;
        _config.PlaySelectionSound = PlaySelectionSoundCheck.IsChecked == true;
        _config.EnableControllerVibration = ControllerVibrationCheck.IsChecked == true;
        _config.LaunchOnRelease = LaunchOnReleaseCheck.IsChecked == true;
        _config.LaunchOnClick = LaunchOnClickCheck.IsChecked == true;
        _config.AutoStart = AutoStartCheck.IsChecked == true;
        return true;
    }

    private void SettingsWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_dirty)
        {
            return;
        }

        var result = MessageBox.Show("Save your latest changes before closing?", "Unsaved changes",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (result == MessageBoxResult.Cancel)
        {
            e.Cancel = true;
        }
        else if (result == MessageBoxResult.Yes)
        {
            Save_Click(this, new RoutedEventArgs());
            e.Cancel = _dirty;
        }
    }

    private static string CreateSnapshot(QuickWheelConfig config) =>
        JsonSerializer.Serialize(config);

    private static WheelDefinition CloneWheel(WheelDefinition source)
    {
        var clone = JsonSerializer.Deserialize<WheelDefinition>(JsonSerializer.Serialize(source))
                    ?? WheelDefinition.Create(Guid.NewGuid().ToString("N"), "Wheel Copy", source.SlotCount);
        clone.Id = Guid.NewGuid().ToString("N");
        foreach (var slot in clone.Slots.Concat(clone.OuterSlots).Concat(clone.Slots.SelectMany(slot => slot.Children)))
        {
            slot.Id = Guid.NewGuid().ToString("N");
        }
        clone.Normalize();
        return clone;
    }

    private static void CopySlot(WheelSlot source, WheelSlot destination)
    {
        var clone = JsonSerializer.Deserialize<WheelSlot>(JsonSerializer.Serialize(source)) ?? WheelSlot.Empty();
        destination.DisplayName = clone.DisplayName;
        destination.Target = clone.Target;
        destination.LaunchType = clone.LaunchType;
        destination.Arguments = clone.Arguments;
        destination.WorkingDirectory = clone.WorkingDirectory;
        destination.IconPath = clone.IconPath;
        destination.Children = clone.Children;
        foreach (var child in destination.Children)
        {
            child.Id = Guid.NewGuid().ToString("N");
        }
    }

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
            return;
        }

        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private static void SelectComboItem(ComboBox combo, string value)
    {
        foreach (var candidate in combo.Items.OfType<ComboBoxItem>())
        {
            if (string.Equals(
                    candidate.Content?.ToString(),
                    value,
                    StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedItem = candidate;
                return;
            }
        }
    }

    private static string GetComboText(ComboBox combo, string fallback) =>
        (combo.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? fallback;
}
