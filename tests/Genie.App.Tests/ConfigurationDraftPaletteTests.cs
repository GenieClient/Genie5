using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Highlights;
using Genie.Core.Layout;
using Genie.Core.Persistence;
using Genie.Core.Presets;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

public sealed class ConfigurationDraftPaletteTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private readonly PersistenceService _disk = new();
    private readonly ProfileStore _profiles = new();

    private int _unreachable;   // resolver calls that fail, as for a profile folder that cannot be reached

    private ConfigurationViewModel Open(ConnectionProfile? connected = null) =>
        new(null, _root, _profiles, connected, new WindowSettingsStore(),
            profileDirResolver: ProfileDir);

    private string ProfileDir(ConnectionProfile? p)
    {
        if (_unreachable > 0)
        {
            _unreachable--;
            throw new IOException("profile folder unreachable");
        }
        return p is null ? _root : Path.Combine(_root, p.Name);
    }

    [Fact]
    public void ReopeningConfigurationKeepsEarlierEditsToBothLists()
    {
        var first = Open();
        first.NameHighlightEngine!.Add("Alice", "Gold");
        first.OnNamesChanged();
        first.PresetEngine!.Apply(new PresetRule { Id = "automapper.line", ForegroundColor = "Red" });
        first.OnPresetsChanged();

        var second = Open();
        second.NameHighlightEngine!.Add("Bob", "Green");
        second.OnNamesChanged();
        second.PresetEngine!.Apply(new PresetRule { Id = "automapper.lineclimb", ForegroundColor = "Purple" });
        second.OnPresetsChanged();

        Assert.Equal(new[] { "Alice", "Bob" }, _disk.LoadNames(Path.Combine(_root, "names.json"))
            .Select(n => n.Name).OrderBy(n => n));
        var presets = _disk.LoadPresets(Path.Combine(_root, "presets.json")).ToDictionary(p => p.Id);
        Assert.Equal("Red", presets["automapper.line"].ForegroundColor);
        Assert.Equal("Purple", presets["automapper.lineclimb"].ForegroundColor);
    }

    [Fact]
    public void OtherProfileDraftLoadsCharacterOverridesAndKeepsSharedTwins()
    {
        var connected = _profiles.Add("One", "host", 1, "acct", "", characterName: "One");
        var other = _profiles.Add("Two", "host", 1, "acct", "", characterName: "Two");
        var dir = Directory.CreateDirectory(Path.Combine(_root, other.Name)).FullName;
        _disk.SaveNames(Path.Combine(_root, "names.json"), [new NameRule("Ada", "Gold"), new NameRule("Shared", "Blue")]);
        _disk.SaveNames(Path.Combine(dir, "names.json"), [new NameRule("ADA", "White")]);
        _disk.SavePresets(Path.Combine(_root, "presets.json"), [new PresetRule { Id = "speech", ForegroundColor = "Red" }]);
        _disk.SavePresets(Path.Combine(dir, "presets.json"), [new PresetRule { Id = "speech", ForegroundColor = "Green", HighlightLine = true }]);

        var draft = Open(connected);
        draft.SelectedProfile = other;
        var names = draft.NameHighlightEngine!;
        Assert.Equal("White", names.Get("Ada")?.ForegroundColor);
        Assert.Equal(RuleScope.Character, names.Get("Ada")?.Scope);
        Assert.Equal(RuleScope.Global, names.Get("Shared")?.Scope);
        var speech = draft.PresetEngine!.Get("speech")!;
        Assert.Equal(RuleScope.Character, speech.Scope);
        Assert.True(speech.HighlightLine);
        Assert.Equal("Green", speech.ForegroundColor);

        names.Add("Bob", "Purple");
        draft.OnNamesChanged();
        draft.OnPresetsChanged();
        Assert.Equal(2, _disk.LoadNames(Path.Combine(dir, "names.json")).Count);
        Assert.Equal("Gold", _disk.LoadNames(Path.Combine(_root, "names.json")).Single(n => n.Name == "Ada").ForegroundColor);
        Assert.Equal("Red", _disk.LoadPresets(Path.Combine(_root, "presets.json")).Single(p => p.Id == "speech").ForegroundColor);
        Assert.Equal("Green", Assert.Single(_disk.LoadPresets(Path.Combine(dir, "presets.json"))).ForegroundColor);
    }

    [Fact]
    public void UnusableEntriesDoNotHideValidRows()
    {
        File.WriteAllText(Path.Combine(_root, "names.json"),
            """[null, {"Name": null}, {"Name": "Ada", "ForegroundColor": "Gold"}]""");
        File.WriteAllText(Path.Combine(_root, "presets.json"),
            """[null, {"Id": null}, {"Id": "speech", "ForegroundColor": "Red"}]""");

        var profile = _profiles.Add("Two", "host", 1, "acct", "", characterName: "Two");
        var dir = Directory.CreateDirectory(Path.Combine(_root, profile.Name)).FullName;
        _disk.SaveNames(Path.Combine(dir, "names.json"), [new NameRule("Ada", "White")]);
        _disk.SavePresets(Path.Combine(dir, "presets.json"), [new PresetRule { Id = "speech", ForegroundColor = "Green" }]);

        var draft = Open();
        Assert.Equal("White", draft.NameHighlightEngine!.Get("Ada")?.ForegroundColor);
        Assert.Equal("Green", draft.PresetEngine!.GetForeground("speech"));
        draft.OnNamesChanged();
        draft.OnPresetsChanged();
        Assert.Equal("Gold", Assert.Single(_disk.LoadNames(Path.Combine(_root, "names.json"))).ForegroundColor);
        Assert.Equal("Red", _disk.LoadPresets(Path.Combine(_root, "presets.json")).Single(p => p.Id == "speech").ForegroundColor);
    }

    [Fact]
    public void AFailedDraftLoadIsTriedAgainSoTheNextSaveKeepsTheFiles()
    {
        var profile = _profiles.Add("Two", "host", 1, "acct", "", characterName: "Two");
        var dir = Directory.CreateDirectory(Path.Combine(_root, profile.Name)).FullName;
        _disk.SaveNames(Path.Combine(dir, "names.json"), [new NameRule("Ada", "White")]);
        _disk.SavePresets(Path.Combine(dir, "presets.json"), [new PresetRule { Id = "speech", ForegroundColor = "Green" }]);
        var draft = Open();

        _unreachable = 1;
        Assert.Throws<IOException>(() => draft.NameHighlightEngine);
        _unreachable = 1;
        Assert.Throws<IOException>(() => draft.PresetEngine);

        draft.NameHighlightEngine!.Add("Bob", "Purple");
        draft.OnNamesChanged();
        draft.PresetEngine!.Apply(new PresetRule { Id = "whispers", ForegroundColor = "Blue" });
        draft.OnPresetsChanged();

        Assert.Equal(new[] { "Ada", "Bob" }, _disk.LoadNames(Path.Combine(dir, "names.json"))
            .Select(n => n.Name).OrderBy(n => n));
        var presets = _disk.LoadPresets(Path.Combine(dir, "presets.json")).ToDictionary(p => p.Id);
        Assert.Equal("Green", presets["speech"].ForegroundColor);
        Assert.Equal("Blue", presets["whispers"].ForegroundColor);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
