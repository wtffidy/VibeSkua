using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Messaging;
using Skua.Core.Interfaces;
using Skua.Core.Messaging;
using Skua.Core.Models;
using Skua.Core.Utils;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;

namespace Skua.Core.Plugins;

public delegate void PluginLoadDelegate(IPluginContainer container);

public class PluginManager : IPluginManager
{
    private Dictionary<ISkuaPlugin, IPluginContainer> _plugins = new();

    public List<IPluginContainer> Containers => _plugins.Values.ToList();

    /// <summary>
    /// Gets the effective plugin paths, preferring bundled plugins over user-installed plugins with the same file name.
    /// </summary>
    /// <returns>The ordered plugin assembly paths.</returns>
    public List<string> GetPluginPaths()
    {
        List<string> pluginPaths = new();
        HashSet<string> seenFileNames = new(StringComparer.OrdinalIgnoreCase);

        AddPluginFiles(Path.Combine(AppContext.BaseDirectory, "plugins"), pluginPaths, seenFileNames);
        AddPluginFiles(ClientFileSources.SkuaPluginsDIR, pluginPaths, seenFileNames);

        return pluginPaths;
    }

    /// <summary>
    /// Installs a plugin DLL into the per-user plugin directory without replacing an existing or bundled assembly.
    /// </summary>
    /// <param name="path">The source DLL path.</param>
    /// <param name="installedPath">The effective installed assembly path when installation succeeds.</param>
    /// <returns>An exception when installation fails; otherwise, null.</returns>
    public Exception? Install(string path, out string? installedPath)
    {
        installedPath = null;

        if (string.IsNullOrWhiteSpace(path))
            return new ArgumentException("A plugin DLL path is required.", nameof(path));

        if (!File.Exists(path))
            return new FileNotFoundException("The selected plugin DLL could not be found.", path);

        if (!string.Equals(Path.GetExtension(path), ".dll", StringComparison.OrdinalIgnoreCase))
            return new ArgumentException("Only DLL files can be installed as plugins.", nameof(path));

        try
        {
            _ = AssemblyName.GetAssemblyName(path);

            string sourcePath = Path.GetFullPath(path);
            string fileName = Path.GetFileName(sourcePath);
            string bundledPath = Path.Combine(AppContext.BaseDirectory, "plugins", fileName);

            if (File.Exists(bundledPath))
            {
                if (FilesMatch(sourcePath, bundledPath))
                {
                    installedPath = bundledPath;
                    return null;
                }

                return new IOException($"'{fileName}' is bundled with VibeSkua. The bundled version takes precedence and cannot be replaced by a user-installed plugin.");
            }

            string pluginDirectory = ClientFileSources.SkuaPluginsDIR;
            string destinationPath = Path.Combine(pluginDirectory, fileName);
            Directory.CreateDirectory(pluginDirectory);

            if (File.Exists(destinationPath))
            {
                if (FilesMatch(sourcePath, destinationPath))
                {
                    installedPath = destinationPath;
                    return null;
                }

                return new IOException($"A different version of '{fileName}' is already installed. Close VibeSkua before replacing it, then restart the client.");
            }

            string temporaryPath = Path.Combine(pluginDirectory, $".{Guid.NewGuid():N}.tmp");
            try
            {
                File.Copy(sourcePath, temporaryPath);
                File.Move(temporaryPath, destinationPath);
            }
            finally
            {
                try
                {
                    if (File.Exists(temporaryPath))
                        File.Delete(temporaryPath);
                }
                catch
                {
                    // A failed temporary-file cleanup must not hide the installation result.
                }
            }

            installedPath = destinationPath;
            return null;
        }
        catch (Exception e)
        {
            return e;
        }
    }

    private static void AddPluginFiles(string directory, List<string> pluginPaths, HashSet<string> seenFileNames)
    {
        if (!Directory.Exists(directory))
            return;

        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly)
                         .OrderBy(file => Path.GetFileName(file), StringComparer.OrdinalIgnoreCase))
            {
                if (seenFileNames.Add(Path.GetFileName(file)))
                    pluginPaths.Add(file);
            }
        }
        catch (Exception e)
        {
            Trace.WriteLine($"Could not enumerate plugins in '{directory}': {e.Message}");
        }
    }

    private static bool FilesMatch(string firstPath, string secondPath)
    {
        using FileStream firstStream = File.OpenRead(firstPath);
        using FileStream secondStream = File.OpenRead(secondPath);

        byte[] firstHash = SHA256.HashData(firstStream);
        byte[] secondHash = SHA256.HashData(secondStream);
        return CryptographicOperations.FixedTimeEquals(firstHash, secondHash);
    }

    public void Initialize()
    {
        Directory.CreateDirectory(ClientFileSources.SkuaPluginsDIR);
        Directory.CreateDirectory(Path.Combine(ClientFileSources.SkuaPluginsDIR, "options"));

        foreach (string file in GetPluginPaths())
        {
            Exception? error = Load(file);
            if (error is not null)
                Trace.WriteLine($"Error while loading plugin '{file}': {error.Message}");
        }
    }

    public Exception? Load(string path)
    {
        ISkuaPlugin? plugin = null;

        try
        {
            Assembly asm = Assembly.LoadFrom(path);
            string? assemblyName = asm.GetName().Name;
            if (!string.IsNullOrWhiteSpace(assemblyName) &&
                _plugins.Keys.Any(existing => string.Equals(existing.GetType().Assembly.GetName().Name, assemblyName, StringComparison.OrdinalIgnoreCase)))
            {
                return new InvalidOperationException($"Plugin assembly '{assemblyName}' is already loaded.");
            }

            TypeInfo? type = asm.DefinedTypes.FirstOrDefault(t => typeof(ISkuaPlugin).IsAssignableFrom(t));
            if (type is null)
                return new Exception("Plugin class not found.");

            if (Activator.CreateInstance(type) is not ISkuaPlugin pluginInstance)
                return new Exception("Failed to create plugin instance.");

            plugin = pluginInstance;
            PluginContainer? container = new(plugin);

            // Add to dictionary first to ensure proper tracking
            _plugins.Add(plugin, container);

            try
            {
                plugin.Load(Ioc.Default, Ioc.Default.GetRequiredService<IPluginHelper>());
                container.OptionContainer.SetDefaults();
                container.OptionContainer.Load();
                StrongReferenceMessenger.Default.Send<PluginLoadedMessage, int>(new(container), (int)MessageChannels.Plugins);
                return null;
            }
            catch (Exception loadException)
            {
                // If plugin.Load() fails, remove from dictionary to prevent partial state
                _plugins.Remove(plugin);

                // Attempt to unload the plugin gracefully
                try
                {
                    plugin.Unload();
                }
                catch
                {
                    // Ignore unload exceptions since loading already failed
                }

                throw new Exception($"Failed to initialize plugin: {loadException.Message}", loadException);
            }
        }
        catch (Exception e)
        {
            // Ensure cleanup if we have references but something went wrong
            if (plugin != null)
            {
                _plugins.Remove(plugin);
            }

            return e;
        }
    }

    /// <summary>
    /// Unloads the given plugin.
    /// </summary>
    /// <param name="plugin">The plugin to unload.</param>
    public void Unload(ISkuaPlugin plugin)
    {
        StrongReferenceMessenger.Default.Send<PluginUnloadedMessage, int>(new(_plugins[plugin]), (int)MessageChannels.Plugins);
        plugin.Unload();
        _plugins.Remove(plugin);
    }

    /// <summary>
    /// Unloads the plugin by it's given name.
    /// </summary>
    /// <param name="pluginName">The name o the plugin to unload.</param>
    public void Unload(string pluginName)
    {
        ISkuaPlugin? plugin = Containers.Find(x => x.ToString() == pluginName)?.Plugin;
        if (plugin is null)
            return;

        StrongReferenceMessenger.Default.Send<PluginUnloadedMessage, int>(new(_plugins[plugin]), (int)MessageChannels.Plugins);
        plugin.Unload();
        _plugins.Remove(plugin);
    }

    /// <summary>
    /// Gets the container for the given plugin.
    /// </summary>
    /// <param name="plugin">The plugin to get the container for.</param>
    /// <returns>The plugin's container.</returns>
    public IPluginContainer? GetContainer(ISkuaPlugin plugin)
    {
        return _plugins.TryGetValue(plugin, out IPluginContainer? container) ? container : null;
    }

    /// <summary>
    /// Gets the container for the given plugin name.
    /// </summary>
    /// <param name="pluginName">Name of the plugin to get the container for.</param>
    /// <returns>The plugin's container</returns>
    public IPluginContainer? GetContainer(string pluginName)
    {
        return Containers.Exists(x => x.ToString() == pluginName) ? Containers.Find(x => x.ToString() == pluginName) : null;
    }

    /// <summary>
    /// Gets the container for the plugin with the given type.
    /// </summary>
    /// <typeparam name="T">The type of the plugin to get the container for.</typeparam>
    /// <returns>The container for the plugin with the given type.</returns>
    public IPluginContainer GetContainer<T>() where T : ISkuaPlugin
    {
        return _plugins.FirstOrDefault(kvp => kvp.Key is T).Value;
    }
}