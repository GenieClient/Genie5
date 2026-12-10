using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Layout;
using Genie.Core.Persistence;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

/// <summary>
/// Configuration ▸ Layout for a profile that is not the connected one
/// (public #528).
///
/// <para>The Layout tab was handed the live window-settings store whichever
/// profile was picked. With character B connected and profile A picked, the
/// tab showed B's settings, Apply changed B's open windows, and the save wrote
/// B's settings over A's own <c>windows.json</c>. A picked profile that is not
/// the live one now gets a draft read from its own files, as the other tabs
/// do, and the live store is left alone.</para>
/// </summary>
public sealed class ConfigurationWindowSettingsDraftTests : IDisposable
{
    private readonly string _root;
    private readonly string _configDir;
    private readonly ProfileStore _store = new();
    private readonly PersistenceService _p = new();
    private readonly ConnectionProfile _a;
    private readonly ConnectionProfile _b;

    public ConfigurationWindowSettingsDraftTests()
    {
        _root      = Path.Combine(Path.GetTempPath(), "genie_cfg528_" + Guid.NewGuid().ToString("N"));
        _configDir = Path.Combine(_root, "Config");
        Directory.CreateDirectory(_configDir);
        _a = _store.Add("Alpha", "host", 11024, "ACCT", "", characterName: "Alpha");
        _b = _store.Add("Beta",  "host", 11024, "ACCT", "", characterName: "Beta");
        Directory.CreateDirectory(Dir(_a));
        Directory.CreateDirectory(Dir(_b));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private string Dir(ConnectionProfile? p) =>
        p is null ? _configDir : Path.Combine(_root, "Profiles", p.CharacterName + "-ACCT");

    private string WindowsFile(ConnectionProfile? p) => Path.Combine(Dir(p), "windows.json");

    private static WindowSettingsPersistenceModel Row(string id, double fontSize, bool timestamp = false) =>
        new() { Id = id, DisplayTitle = "", FontFamily = "", FontSize = fontSize, Foreground = "Default",
                Timestamp = timestamp, EchoToMain = true, WordWrap = true, HasIfClosed = true,
                IfClosedRevision = WindowSettingsStore.IfClosedRevision };

    /// <summary>The live store as a session connected on Beta holds it: the
    /// Game window at size 20, from Beta's own file.</summary>
    private WindowSettingsStore LiveForBeta()
    {
        _p.SaveWindowSettings(WindowsFile(_b), new[] { Row("game-text", 20) });
        var live = new WindowSettingsStore();
        live.Register("game-text", "Game");
        live.Register("talk", "Talk");
        foreach (var m in _p.LoadWindowSettings(WindowsFile(_b))) live.Apply(m, RuleScope.Character);
        return live;
    }

    private ConfigurationViewModel Dialog(WindowSettingsStore live, ConnectionProfile? connected) =>
        new(core: null, configRoot: _configDir, profiles: _store, connectedProfile: connected,
            windowSettings: live, profileDirResolver: Dir);

    private WindowSettingsPersistenceModel Saved(ConnectionProfile? p, string id) =>
        _p.LoadWindowSettings(WindowsFile(p)).Single(m => m.Id == id);

    [Fact]
    public void The_connected_profile_edits_the_live_store()
    {
        var live = LiveForBeta();
        var vm   = Dialog(live, connected: _b);

        Assert.Same(live, vm.WindowSettings);
    }

    [Fact]
    public void Another_profile_shows_its_own_saved_settings()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14) });
        var live = LiveForBeta();
        var vm   = Dialog(live, connected: _b);

        vm.SelectedProfile = _a;

        Assert.NotSame(live, vm.WindowSettings);
        Assert.Equal(14, vm.WindowSettings.Get("game-text").FontSize);        // Alpha's, not Beta's 20
        Assert.Equal(new[] { "game-text", "talk" }, vm.WindowSettings.All.Keys.OrderBy(k => k).ToArray());
    }

    [Fact]
    public void An_edit_for_another_profile_is_saved_to_it_and_leaves_the_open_windows_alone()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14) });
        var live     = LiveForBeta();
        var liveGame = live.Get("game-text");
        var repaints = 0;
        liveGame.Changed += () => repaints++;
        var betaBefore = File.ReadAllText(WindowsFile(_b));
        var vm = Dialog(live, connected: _b);
        vm.SelectedProfile = _a;

        // As the Layout tab's Apply does: change the row, tell it, save.
        var draftGame = vm.WindowSettings.Get("game-text");
        draftGame.Timestamp = true;
        draftGame.NotifyChanged();
        vm.OnWindowSettingsChanged();

        Assert.Equal(14, Saved(_a, "game-text").FontSize);                    // Alpha keeps its size
        Assert.True(Saved(_a, "game-text").Timestamp);
        Assert.False(liveGame.Timestamp);                                     // Beta's window: untouched
        Assert.Equal(20, liveGame.FontSize);
        Assert.Equal(0, repaints);
        Assert.Equal(betaBefore, File.ReadAllText(WindowsFile(_b)));
    }

    [Fact]
    public void Back_on_the_connected_profile_the_live_store_is_edited_again()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14) });
        var live = LiveForBeta();
        var vm   = Dialog(live, connected: _b);

        vm.SelectedProfile = _a;
        var firstDraft = vm.WindowSettings;
        vm.SelectedProfile = _b;
        Assert.Same(live, vm.WindowSettings);

        live.Get("game-text").Timestamp = true;
        vm.OnWindowSettingsChanged();
        Assert.True(Saved(_b, "game-text").Timestamp);
        Assert.False(Saved(_a, "game-text").Timestamp);

        vm.SelectedProfile = _a;                                              // read again from disk
        Assert.NotSame(firstDraft, vm.WindowSettings);
        Assert.Equal(14, vm.WindowSettings.Get("game-text").FontSize);
    }

    [Fact]
    public void A_profile_with_no_file_of_its_own_starts_from_the_shared_settings_and_the_defaults()
    {
        _p.SaveWindowSettings(WindowsFile(null), new[] { Row("talk", 16) });
        var live = LiveForBeta();
        live.Get("talk").FontSize = 30;                                       // Beta's session only
        var vm = Dialog(live, connected: _b);
        vm.SelectedProfile = _a;

        var talk = vm.WindowSettings.Get("talk");
        var game = vm.WindowSettings.Get("game-text");
        Assert.Equal(16, talk.FontSize);
        Assert.Equal(RuleScope.Global, talk.Scope);
        Assert.Equal(13, game.FontSize);                                      // the registered default
        Assert.Equal("Game", game.DisplayTitle);

        vm.OnWindowSettingsChanged();

        Assert.Equal("game-text", Assert.Single(_p.LoadWindowSettings(WindowsFile(_a))).Id);
        Assert.Equal(16, Saved(null, "talk").FontSize);                       // the shared row stays shared
    }

    [Fact]
    public void A_row_for_a_window_this_session_has_not_opened_survives_the_save()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14), Row("plugin:notes", 18) });
        var vm = Dialog(LiveForBeta(), connected: _b);
        vm.SelectedProfile = _a;

        vm.WindowSettings.Get("game-text").Timestamp = true;
        vm.OnWindowSettingsChanged();

        Assert.Equal(18, Saved(_a, "plugin:notes").FontSize);
    }

    [Fact]
    public void Resetting_a_window_to_the_shared_row_for_another_profile_leaves_the_open_window_alone()
    {
        _p.SaveWindowSettings(WindowsFile(null), new[] { Row("talk", 16) });
        _p.SaveWindowSettings(WindowsFile(_a),   new[] { Row("talk", 22) });
        var live = LiveForBeta();
        live.Get("talk").FontSize = 30;
        var vm = Dialog(live, connected: _b);
        vm.SelectedProfile = _a;
        Assert.Equal(22, vm.WindowSettings.Get("talk").FontSize);

        Assert.True(vm.RestoreGlobalTwin("windows.json", "talk"));

        Assert.Equal(16, vm.WindowSettings.Get("talk").FontSize);
        Assert.Equal(30, live.Get("talk").FontSize);
    }

    [Fact]
    public void With_no_profile_connected_the_shared_entry_is_live_and_a_saved_profile_is_a_draft()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14) });
        var live = new WindowSettingsStore();
        live.Register("game-text", "Game");
        var vm = Dialog(live, connected: null);

        Assert.Same(_a, vm.SelectedProfile);                                  // the dialog opens on the first profile
        Assert.NotSame(live, vm.WindowSettings);
        Assert.Equal(14, vm.WindowSettings.Get("game-text").FontSize);

        vm.SelectedProfile = null;                                            // (no profile / global)
        Assert.Same(live, vm.WindowSettings);
    }

    [Fact]
    public void Opening_the_dialog_with_no_profile_connected_does_not_write_the_session_over_a_profile()
    {
        _p.SaveWindowSettings(WindowsFile(_a), new[] { Row("game-text", 14, timestamp: true) });
        var live = new WindowSettingsStore();
        live.Register("game-text", "Game");                                   // size 13, no timestamp
        var vm = Dialog(live, connected: null);

        vm.OnWindowSettingsChanged();                                         // Apply with nothing changed

        Assert.Equal(14, Saved(_a, "game-text").FontSize);
        Assert.True(Saved(_a, "game-text").Timestamp);
    }
}
