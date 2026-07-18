using System.Diagnostics;
using QuickWheel.Models;

namespace QuickWheel.Services;

public interface ILaunchHandler
{
    bool CanHandle(WheelSlot slot);
    Task LaunchAsync(WheelSlot slot, CancellationToken cancellationToken = default);
}

public sealed class LauncherService
{
    private readonly IReadOnlyList<ILaunchHandler> _handlers;

    public LauncherService(IEnumerable<ILaunchHandler>? pluginHandlers = null)
    {
        var handlers = new List<ILaunchHandler>
        {
            new CommandLaunchHandler(),
            new ShellLaunchHandler()
        };

        if (pluginHandlers is not null)
        {
            handlers.InsertRange(0, pluginHandlers);
        }

        _handlers = handlers;
    }

    public async Task LaunchAsync(WheelSlot? slot, CancellationToken cancellationToken = default)
    {
        if (slot is null || slot.IsEmpty)
        {
            return;
        }

        var handler = _handlers.FirstOrDefault(candidate => candidate.CanHandle(slot))
                      ?? throw new InvalidOperationException($"No launch handler supports {slot.LaunchType}.");

        await handler.LaunchAsync(slot, cancellationToken);
    }
}

internal sealed class ShellLaunchHandler : ILaunchHandler
{
    public bool CanHandle(WheelSlot slot) => slot.LaunchType != LaunchType.Command;

    public Task LaunchAsync(WheelSlot slot, CancellationToken cancellationToken = default)
    {
        var target = Environment.ExpandEnvironmentVariables(slot.Target.Trim());

        if (slot.LaunchType == LaunchType.Steam &&
            !target.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
        {
            target = $"steam://rungameid/{target}";
        }

        var info = new ProcessStartInfo
        {
            FileName = target,
            Arguments = Environment.ExpandEnvironmentVariables(slot.Arguments ?? string.Empty),
            UseShellExecute = true
        };

        var workingDirectory = Environment.ExpandEnvironmentVariables(slot.WorkingDirectory ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(workingDirectory))
        {
            info.WorkingDirectory = workingDirectory;
        }

        Process.Start(info);
        return Task.CompletedTask;
    }
}

internal sealed class CommandLaunchHandler : ILaunchHandler
{
    public bool CanHandle(WheelSlot slot) => slot.LaunchType == LaunchType.Command;

    public Task LaunchAsync(WheelSlot slot, CancellationToken cancellationToken = default)
    {
        var command = Environment.ExpandEnvironmentVariables(slot.Target);
        var info = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/D /S /C \"{command}\"",
            WorkingDirectory = string.IsNullOrWhiteSpace(slot.WorkingDirectory)
                ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                : Environment.ExpandEnvironmentVariables(slot.WorkingDirectory),
            UseShellExecute = false,
            CreateNoWindow = true
        };

        Process.Start(info);
        return Task.CompletedTask;
    }
}
