using System;
using System.IO;
using System.Linq;
using Genie.App.ViewModels;
using Genie.Core.Layout;
using Genie.Core.Persistence;
using Genie.Core.Profiles;
using Genie.Core.Triggers;
using Xunit;

namespace Genie.App.Tests;

public sealed class RuleDraftLoadTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory().FullName;
    private readonly PersistenceService _disk = new();
    private readonly ProfileStore _profiles = new();
    private readonly string _profile;
    private bool _failLookup;

    public RuleDraftLoadTests()
    {
        _profiles.Add("Two", "host", 1, "acct", "", characterName: "Two");
        _profile = Directory.CreateDirectory(Path.Combine(_root, "Two")).FullName;
    }

    private ConfigurationViewModel Open() =>
        new(null, _root, _profiles, null, new WindowSettingsStore(),
            profileDirResolver: _ => _failLookup ? throw new IOException("folder unavailable") : _profile);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LockedTriggerFileIsRetriedBeforeAnEdit(bool shared)
    {
        var path = Path.Combine(shared ? _root : _profile, "triggers.json");
        _disk.SaveTriggers(path, [new TriggerRule("first", "#echo first")]);
        var vm = Open();
        using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.NotNull(vm.GagEngine); // the first tab can cache both folders
            Assert.ThrowsAny<IOException>(() => vm.TriggerEngine);
        }

        var draft = vm.TriggerEngine!;
        Assert.Equal("first", Assert.Single(draft.Triggers).Pattern);
        draft.AddTrigger("second", "#echo second");
        vm.OnTriggersChanged();
        Assert.Equal(new[] { "first", "second" }, Open().TriggerEngine!.Triggers.Select(t => t.Pattern).Order());
        Assert.Equal("first", _disk.LoadTriggers(path).First().Pattern);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[{\"Pattern\":\"one\",\"Action\":\"#echo hello\"},null]")]
    public void AnIncompleteListCannotBeSavedOverTheOriginal(string json)
    {
        var path = Path.Combine(_profile, "triggers.json");
        File.WriteAllText(path, json);
        var vm = Open();
        Assert.ThrowsAny<IOException>(() => vm.OnTriggersChanged());
        Assert.Equal(json, File.ReadAllText(path));
    }

    [Fact]
    public void FailedLookupDoesNotLeaveAnEmptyTriggerDraft()
    {
        _disk.SaveTriggers(Path.Combine(_profile, "triggers.json"), [new TriggerRule("first", "#echo first")]);
        var vm = Open();
        _failLookup = true;
        Assert.ThrowsAny<IOException>(() => vm.TriggerEngine);
        _failLookup = false;
        Assert.Equal("first", Assert.Single(vm.TriggerEngine!.Triggers).Pattern);
    }

    [Theory]
    [InlineData("classes")]
    [InlineData("highlights")]
    [InlineData("triggers")]
    [InlineData("substitutes")]
    [InlineData("gags")]
    [InlineData("shunts")]
    [InlineData("aliases")]
    [InlineData("macros")]
    [InlineData("variables")]
    public void InvalidFileBlocksOnlyItsDraftAndDoesNotReplaceTheFile(string kind)
    {
        string path = Path.Combine(_profile, kind + ".json");
        File.WriteAllText(path, "[");
        var vm = Open();
        object? Draft() => kind switch
        {
            "classes" => vm.ClassEngine,
            "highlights" => vm.HighlightEngine,
            "triggers" => vm.TriggerEngine,
            "substitutes" => vm.SubstituteEngine,
            "gags" => vm.GagEngine,
            "shunts" => vm.ShuntEngine,
            "aliases" => vm.AliasEngine,
            "macros" => vm.MacroEngine,
            "variables" => vm.VariableStore,
            _ => throw new ArgumentException(kind)
        };
        Assert.Contains(kind + ".json", Assert.ThrowsAny<IOException>(Draft).Message);
        if (kind != "aliases") Assert.NotNull(vm.AliasEngine);
        Assert.Equal("[", File.ReadAllText(path));
        File.WriteAllText(path, "[]");
        Assert.NotNull(Draft());
        Assert.Same(Draft(), Draft());
    }

    public void Dispose() => Directory.Delete(_root, true);
}
