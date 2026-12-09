using Genie.Plugins;

namespace Genie.TestPlugin;

// Two registrations in the same assembly exercise file-level unload and reload.
public class PalettePlugin : IGeniePlugin
{
    public PalettePlugin() : this("test.palette") { }
    public PalettePlugin(string id) : this(id, typeof(PalettePlugin).Assembly.GetName().Version!.ToString(3)) { }
    public PalettePlugin(string id, string version) { Id = id; Version = version; }
    public string Id { get; }
    public string Name => Id;
    public string Version { get; }
    public string Author => "Test";
    public string Description => "";
#if NEEDS_NEWER_HOST
    public string MinHostVersion => "999.0.0";   // the build the host turns down
#else
    public string MinHostVersion => "";
#endif
    public bool Enabled { get; set; } = true;
    public void Initialize(IPluginHost host) { }
    public void Shutdown() { }
    public string OnGameText(string text, string stream) => text;
    public string OnInput(string input) => input;
    public void OnXml(string xml) { }
    public void OnCommandSent(string command) { }
    public void OnPrompt() { }
    public void OnVariableChanged(string name, string value) { }
}

public sealed class SecondPalettePlugin() : PalettePlugin("test.palette.second");
