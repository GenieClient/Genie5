using Genie.Core.Layout;
using Genie.Core.Persistence;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>Public #500: removing a window of your own forgets its settings, so
/// the next windows.json save no longer writes it.</summary>
public class WindowSettingsStoreUnregisterTests
{
    [Fact]
    public void A_registered_window_is_forgotten()
    {
        var store = new WindowSettingsStore();
        store.Register("pluginwin:expmods", "ExpMods").Timestamp = true;

        Assert.True(store.Unregister("pluginwin:expmods"));
        Assert.False(store.All.ContainsKey("pluginwin:expmods"));
        Assert.DoesNotContain(store.ScopedRows(), r => r.Row.Id == "pluginwin:expmods");
    }

    [Fact]
    public void A_held_row_is_forgotten_too()
    {
        var store = new WindowSettingsStore();
        store.Apply(new WindowSettingsPersistenceModel { Id = "pluginwin:data", DisplayTitle = "Data" });
        Assert.Contains(store.ScopedRows(), r => r.Row.Id == "pluginwin:data");

        Assert.True(store.Unregister("pluginwin:data"));
        Assert.DoesNotContain(store.ScopedRows(), r => r.Row.Id == "pluginwin:data");
    }

    [Fact]
    public void An_unknown_id_is_a_no_op() =>
        Assert.False(new WindowSettingsStore().Unregister("pluginwin:nothing"));
}
