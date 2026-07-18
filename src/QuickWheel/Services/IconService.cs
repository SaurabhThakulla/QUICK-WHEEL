using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QuickWheel.Models;

namespace QuickWheel.Services;

public sealed class IconService
{
    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? GetIcon(WheelSlot slot)
    {
        var key = $"{slot.IconPath}|{slot.Target}";
        if (_cache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var icon = LoadIcon(slot);
        if (icon is Freezable freezable && freezable.CanFreeze)
        {
            freezable.Freeze();
        }

        _cache[key] = icon;
        return icon;
    }

    public void ClearCache() => _cache.Clear();

    private static ImageSource? LoadIcon(WheelSlot slot)
    {
        var customPath = Environment.ExpandEnvironmentVariables(slot.IconPath ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return LoadBitmap(customPath);
        }

        var target = Environment.ExpandEnvironmentVariables(slot.Target ?? string.Empty);
        if (File.Exists(target))
        {
            try
            {
                using var icon = Icon.ExtractAssociatedIcon(target);
                if (icon is not null)
                {
                    return Imaging.CreateBitmapSourceFromHIcon(
                        icon.Handle,
                        Int32Rect.Empty,
                        BitmapSizeOptions.FromWidthAndHeight(64, 64));
                }
            }
            catch
            {
                // Fall back to the slot glyph.
            }
        }

        return null;
    }

    private static ImageSource LoadBitmap(string path)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.UriSource = new Uri(path, UriKind.Absolute);
        image.DecodePixelWidth = 128;
        image.EndInit();
        return image;
    }
}
