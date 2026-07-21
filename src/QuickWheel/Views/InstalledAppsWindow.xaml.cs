using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace QuickWheel.Views;

public partial class InstalledAppsWindow : Window
{
    private sealed record AppEntry(string Name, string Path);
    private readonly List<AppEntry> _allApps;

    public string? SelectedPath { get; private set; }

    public InstalledAppsWindow()
    {
        InitializeComponent();
        _allApps = LoadInstalledApps();
        AppsList.ItemsSource = _allApps;
        if (_allApps.Count > 0) AppsList.SelectedIndex = 0;
    }

    private static List<AppEntry> LoadInstalledApps()
    {
        var roots = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu)
        };

        return roots.Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateFiles(root, "*.lnk", SearchOption.AllDirectories))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => new AppEntry(Path.GetFileNameWithoutExtension(path), path))
            .OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void SearchText_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = SearchText.Text.Trim();
        AppsList.ItemsSource = string.IsNullOrWhiteSpace(query)
            ? _allApps
            : _allApps.Where(app => app.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase)).ToList();
        if (AppsList.Items.Count > 0) AppsList.SelectedIndex = 0;
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AcceptSelection();
    private void AppsList_MouseDoubleClick(object sender, MouseButtonEventArgs e) => AcceptSelection();

    private void AcceptSelection()
    {
        if (AppsList.SelectedItem is not AppEntry app) return;
        SelectedPath = app.Path;
        DialogResult = true;
    }
}
