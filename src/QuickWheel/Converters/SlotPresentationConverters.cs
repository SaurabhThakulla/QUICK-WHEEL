using System.Globalization;
using System.Windows.Data;
using QuickWheel.Models;
using QuickWheel.Services;

namespace QuickWheel.Converters;

public sealed class SlotIconConverter : IValueConverter
{
    private static readonly IconService IconService = new();

    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is WheelSlot slot ? IconService.GetIcon(slot) : null;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class SlotGlyphConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var type = value is LaunchType launchType ? launchType : LaunchType.File;
        return type switch
        {
            LaunchType.Application => "▦",
            LaunchType.Shortcut => "↗",
            LaunchType.Folder => "▱",
            LaunchType.Url => "◎",
            LaunchType.Steam => "◉",
            LaunchType.Command => ">_",
            _ => "▤"
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
