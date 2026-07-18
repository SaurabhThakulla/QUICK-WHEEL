using System.Diagnostics;
using System.Runtime.InteropServices;
using QuickWheel.Models;

namespace QuickWheel.Services;

public sealed class ActiveApplicationProfileService : IDisposable
{
    private readonly Func<QuickWheelConfig?> _configProvider;
    private readonly Timer _timer;
    private string? _lastProcessName;

    public event Action<string>? ProfileRequested;

    public ActiveApplicationProfileService(Func<QuickWheelConfig?> configProvider)
    {
        _configProvider = configProvider;
        _timer = new Timer(Poll, null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start() => _timer.Change(500, 750);

    private void Poll(object? state)
    {
        try
        {
            var processName = GetForegroundProcessName();
            if (string.IsNullOrWhiteSpace(processName) ||
                string.Equals(processName, _lastProcessName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _lastProcessName = processName;
            var config = _configProvider();
            if (config is null)
            {
                return;
            }

            foreach (var profile in config.Profiles)
            {
                if (profile.AutomaticRules.Any(rule =>
                        rule.Enabled && WildcardMatch(processName, rule.ProcessName)))
                {
                    ProfileRequested?.Invoke(profile.Id);
                    return;
                }
            }
        }
        catch
        {
            // Foreground-process inspection is best effort.
        }
    }

    private static string? GetForegroundProcessName()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero)
        {
            return null;
        }

        _ = GetWindowThreadProcessId(window, out var processId);
        if (processId == 0)
        {
            return null;
        }

        using var process = Process.GetProcessById((int)processId);
        return process.ProcessName;
    }

    private static bool WildcardMatch(string value, string pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern))
        {
            return false;
        }

        value = value.Trim();
        pattern = Path.GetFileNameWithoutExtension(pattern.Trim());

        var valueIndex = 0;
        var patternIndex = 0;
        var starIndex = -1;
        var matchIndex = 0;

        while (valueIndex < value.Length)
        {
            if (patternIndex < pattern.Length &&
                (pattern[patternIndex] == '?' ||
                 char.ToUpperInvariant(pattern[patternIndex]) ==
                 char.ToUpperInvariant(value[valueIndex])))
            {
                patternIndex++;
                valueIndex++;
            }
            else if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
            {
                starIndex = patternIndex++;
                matchIndex = valueIndex;
            }
            else if (starIndex >= 0)
            {
                patternIndex = starIndex + 1;
                valueIndex = ++matchIndex;
            }
            else
            {
                return false;
            }
        }

        while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
        {
            patternIndex++;
        }

        return patternIndex == pattern.Length;
    }

    public void Dispose() => _timer.Dispose();

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
}
