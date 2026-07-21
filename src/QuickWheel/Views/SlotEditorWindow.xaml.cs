using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using QuickWheel.Models;

namespace QuickWheel.Views;

public partial class SlotEditorWindow : Window
{
    private sealed record LaunchTypeOption(LaunchType Value, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly WheelSlot _slot;

    private LaunchType SelectedLaunchType =>
        TypeCombo.SelectedItem is LaunchTypeOption option
            ? option.Value
            : LaunchType.File;

    public SlotEditorWindow(WheelSlot slot, LaunchType? initialType = null)
    {
        InitializeComponent();
        _slot = slot;

        var typeOptions = new[]
        {
            new LaunchTypeOption(LaunchType.Application, "Application"),
            new LaunchTypeOption(LaunchType.Folder, "Folder"),
            new LaunchTypeOption(LaunchType.Url, "Website"),
            new LaunchTypeOption(LaunchType.File, "File"),
            new LaunchTypeOption(LaunchType.Shortcut, "Windows shortcut"),
            new LaunchTypeOption(LaunchType.Steam, "Steam game"),
            new LaunchTypeOption(LaunchType.Command, "Command (advanced)")
        };
        TypeCombo.ItemsSource = typeOptions;
        NameText.Text = slot.DisplayName;
        var selectedType = initialType ?? slot.LaunchType;
        TypeCombo.SelectedItem = typeOptions.First(option => option.Value == selectedType);
        TargetText.Text = slot.Target;
        ArgumentsText.Text = slot.Arguments;
        WorkingDirectoryText.Text = slot.WorkingDirectory;
        IconPathText.Text = slot.IconPath;
        ChildList.ItemsSource = slot.Children;
        UpdateTargetHint();
    }

    private void TypeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateTargetHint();

    private void UpdateTargetHint()
    {
        var type = SelectedLaunchType;

        TargetHintText.Text = type switch
        {
            LaunchType.Application => "Select an EXE application. Its icon is extracted automatically.",
            LaunchType.Shortcut => "Select a Windows .lnk shortcut.",
            LaunchType.Folder => "Select the folder that should open.",
            LaunchType.Url => "Enter a complete URL, for example https://example.com.",
            LaunchType.Steam => "Enter a Steam app ID or a steam:// URL.",
            LaunchType.Command => "Enter a command to run through cmd.exe.",
            _ => "Select any file that Windows can open."
        };
    }

    private void BrowseTarget_Click(object sender, RoutedEventArgs e)
    {
        var type = SelectedLaunchType;

        if (type == LaunchType.Folder)
        {
            var folderDialog = new OpenFolderDialog
            {
                Title = "Choose a folder",
                Multiselect = false
            };

            if (folderDialog.ShowDialog(this) == true)
            {
                TargetText.Text = folderDialog.FolderName;
                if (string.IsNullOrWhiteSpace(NameText.Text))
                {
                    NameText.Text = new DirectoryInfo(folderDialog.FolderName).Name;
                }
            }

            return;
        }

        if (type is LaunchType.Url or LaunchType.Steam or LaunchType.Command)
        {
            TargetText.Focus();
            TargetText.SelectAll();
            return;
        }

        var filter = type switch
        {
            LaunchType.Application => "Applications|*.exe|All files|*.*",
            LaunchType.Shortcut => "Windows shortcuts|*.lnk;*.url|All files|*.*",
            _ => "All files|*.*"
        };

        var dialog = new OpenFileDialog
        {
            Title = "Choose a target",
            Filter = filter,
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            TargetText.Text = dialog.FileName;
            if (string.IsNullOrWhiteSpace(NameText.Text))
            {
                NameText.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
            }
        }
    }

    private void BrowseWorkingDirectory_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Choose a working directory",
            Multiselect = false
        };

        if (dialog.ShowDialog(this) == true)
        {
            WorkingDirectoryText.Text = dialog.FolderName;
        }
    }

    private void BrowseIcon_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Choose a custom icon",
            Filter = "Image icons|*.png;*.ico|All files|*.*",
            CheckFileExists = true
        };

        if (dialog.ShowDialog(this) == true)
        {
            IconPathText.Text = dialog.FileName;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var target = TargetText.Text.Trim();
        var type = SelectedLaunchType;

        if (string.IsNullOrWhiteSpace(target))
        {
            MessageBox.Show(
                "Enter or choose a target before saving this slot.",
                "Target required",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            TargetText.Focus();
            return;
        }

        if (type == LaunchType.Url &&
            !Uri.TryCreate(target, UriKind.Absolute, out _))
        {
            MessageBox.Show(
                "Enter a complete website address such as https://example.com.",
                "Invalid website",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            TargetText.Focus();
            return;
        }

        _slot.DisplayName = NameText.Text.Trim();
        _slot.LaunchType = type;
        _slot.Target = target;
        _slot.Arguments = ArgumentsText.Text.Trim();
        _slot.WorkingDirectory = WorkingDirectoryText.Text.Trim();
        _slot.IconPath = IconPathText.Text.Trim();

        DialogResult = true;
    }

    private void AddChild_Click(object sender, RoutedEventArgs e)
    {
        var child = WheelSlot.Empty();
        var editor = new SlotEditorWindow(child) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            _slot.Children.Add(child);
            ChildList.Items.Refresh();
        }
    }

    private void RemoveChild_Click(object sender, RoutedEventArgs e)
    {
        if (ChildList.SelectedItem is WheelSlot child)
        {
            _slot.Children.Remove(child);
            ChildList.Items.Refresh();
        }
    }

    private void MoveChildUp_Click(object sender, RoutedEventArgs e) => MoveSelectedChild(-1);

    private void MoveChildDown_Click(object sender, RoutedEventArgs e) => MoveSelectedChild(1);

    private void MoveSelectedChild(int direction)
    {
        if (ChildList.SelectedItem is not WheelSlot child)
        {
            return;
        }

        var index = _slot.Children.IndexOf(child);
        var target = index + direction;
        if (index < 0 || target < 0 || target >= _slot.Children.Count)
        {
            return;
        }

        _slot.Children.RemoveAt(index);
        _slot.Children.Insert(target, child);
        ChildList.Items.Refresh();
        ChildList.SelectedItem = child;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) =>
        DialogResult = false;

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) =>
        DialogResult = false;

}
