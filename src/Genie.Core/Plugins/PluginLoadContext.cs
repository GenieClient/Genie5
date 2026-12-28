using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;

namespace Genie.Core.Plugins;

/// <summary>
/// Isolated, collectible load context for one plugin DLL. Each plugin gets its
/// own context so it can be unloaded/reloaded and so two plugins can't clash on
/// dependency versions.
///
/// <para><b>Critical:</b> the shared contract assembly
/// (<c>Genie.Plugins.Abstractions</c>) and the framework are deliberately NOT
/// loaded into this context — <see cref="Load"/> returns null for them so they
/// resolve from the host's default context. That makes the plugin's
/// <c>IGeniePlugin</c> the <i>same</i> type as the host's, so the
/// <c>is IGeniePlugin</c> check and casts actually succeed. Loading a private
/// copy here would create a distinct type identity and every cast would fail.</para>
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginPath)
        : base(name: $"plugin:{Path.GetFileNameWithoutExtension(pluginPath)}", isCollectible: true)
        => _resolver = new AssemblyDependencyResolver(pluginPath);

    /// <summary>Suffix of the copies <see cref="Open"/> loads and of the files an
    /// update moves aside; <see cref="PluginManager.DiscoverAndLoad"/> sweeps them.</summary>
    internal const string ImageSuffix = ".plugin-image";

    // While any context still uses the image of a path, the runtime hands that
    // image to a new load of the same path, even after an update replaced the
    // file (Linux and Windows alike). Compare module IDs before registering
    // anything. Most loads keep their normal Assembly.Location.
    //
    // `check` sees the open file before anything is loaded from it and throws
    // to refuse it. The file stays open, without write sharing, until the load
    // is over, so what was checked is what is loaded.
    public static PluginLoadContext Open(string path, out Assembly assembly, Action<Stream>? check = null)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        if (check is not null)
        {
            check(file);
            file.Position = 0;
        }
        var context = new PluginLoadContext(path);
        try
        {
            // Load before reading the module ID: a file that is not an assembly fails as before.
            assembly = context.LoadFromAssemblyPath(path);
            if (assembly.ManifestModule.ModuleVersionId == ModuleId(file)) return context;
            context.Unload();
            context = new PluginLoadContext(path);
            assembly = context.LoadSnapshot(path, file);
            return context;
        }
        catch
        {
            context.Unload();
            throw;
        }
    }

    private static Guid ModuleId(Stream file)
    {
        using var pe = new PEReader(file, PEStreamOptions.LeaveOpen);
        var metadata = pe.GetMetadataReader();
        return metadata.GetGuid(metadata.GetModuleDefinition().Mvid);
    }

    private Assembly LoadSnapshot(string path, Stream file)
    {
        // Keep Assembly.Location beside the plugin's settings and dependencies.
        // The suffix excludes the snapshot from DLL discovery.
        var snapshot = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName() + ImageSuffix);
        var output = new FileStream(snapshot, FileMode.CreateNew, FileAccess.Write, FileShare.Read | FileShare.Delete);
        try
        {
            using (output)
            {
                // Held before the writer closes, so a Genie starting now does not
                // sweep the copy. On Linux the writer's lock follows its open by an instant.
                var lease = new FileStream(snapshot, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
                Unloading += _ => lease.Dispose();
                file.Position = 0;
                file.CopyTo(output);
            }
            return LoadFromAssemblyPath(snapshot);
        }
        catch
        {
            File.Delete(snapshot);
            throw;
        }
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        // Unify the shared contract with the host (see class remarks). Returning
        // null lets the default context supply the already-loaded copy.
        if (assemblyName.Name == "Genie.Plugins.Abstractions")
            return null;

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is not null ? LoadFromAssemblyPath(path) : null;
    }
}
