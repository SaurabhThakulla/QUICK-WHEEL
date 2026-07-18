using System.Reflection;

namespace QuickWheel.Services;

public interface IQuickWheelPlugin
{
    string Name { get; }
    IEnumerable<ILaunchHandler> CreateLaunchHandlers();
}

public sealed class PluginLoader
{
    public IReadOnlyList<ILaunchHandler> LoadHandlers(string pluginDirectory)
    {
        if (!Directory.Exists(pluginDirectory))
        {
            Directory.CreateDirectory(pluginDirectory);
            return [];
        }

        var handlers = new List<ILaunchHandler>();

        foreach (var file in Directory.EnumerateFiles(pluginDirectory, "*.dll"))
        {
            try
            {
                var assembly = Assembly.LoadFrom(file);
                var pluginTypes = assembly.GetTypes()
                    .Where(type =>
                        !type.IsAbstract &&
                        typeof(IQuickWheelPlugin).IsAssignableFrom(type));

                foreach (var type in pluginTypes)
                {
                    if (Activator.CreateInstance(type) is IQuickWheelPlugin plugin)
                    {
                        handlers.AddRange(plugin.CreateLaunchHandlers());
                    }
                }
            }
            catch
            {
                // A broken third-party plugin must not block startup.
            }
        }

        return handlers;
    }
}
