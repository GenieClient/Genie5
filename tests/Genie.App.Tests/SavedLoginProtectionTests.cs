using System;
using System.Collections.Generic;
using System.IO;
using Genie.App.ViewModels;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.App.Tests;

[CollectionDefinition("Keystore", DisableParallelization = true)]
public sealed class KeystoreCollection { }

/// <summary>
/// The startup pass that moves older saved logins onto the keystore key, and
/// says so; or, with no keystore, says once that they stay as they are
/// (public #583).
/// </summary>
[Collection("Keystore")]
public sealed class SavedLoginProtectionTests : IDisposable
{
    private readonly ICredentialKeyStore? _before = ProfileCrypto.KeyStore;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "g5-protect-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _said = new();

    public SavedLoginProtectionTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        ProfileCrypto.KeyStore = _before;
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private sealed class NoKeyring : ICredentialKeyStore
    {
        public string Reason = "no keyring answered";
        public string Name => "the system keyring";
        public KeyLookup TryRead(out byte[]? key, out string? reason)
        {
            key = null;
            reason = Reason;
            return KeyLookup.Unavailable;
        }
        public bool TryWrite(byte[] key, out string? reason) { reason = Reason; return false; }
    }

    private string Path_ => Path.Combine(_dir, "profiles.json");

    private ProfileStore OldFormatProfiles()
    {
        ProfileCrypto.KeyStore = null;
        var written = new ProfileStore();
        written.Add("Old", "eaccess.play.net", 7900, "ACCOUNT", "hunter2", true, "DR", "Renucci");
        Assert.True(written.Save(Path_));
        return written;
    }

    private ProfileStore Loaded()
    {
        var store = new ProfileStore();
        store.Load(Path_);
        return store;
    }

    [Fact]
    public void Older_logins_are_moved_saved_and_announced()
    {
        OldFormatProfiles();
        ProfileCrypto.KeyStore = new MemoryCredentialKeyStore();
        var store = Loaded();

        SavedLoginProtection.Apply(store, Path_, _dir, _said.Add, inUse: null);

        var line = Assert.Single(_said);
        Assert.Contains("1 saved login is now protected", line);
        var onDisk = Loaded();
        Assert.False(onDisk.HasOlderFormatLogins);
        Assert.Equal("hunter2", onDisk.GetPassword(onDisk.Profiles[0]));
    }

    [Fact]
    public void With_no_keystore_it_says_so_once_and_the_login_still_works()
    {
        OldFormatProfiles();
        var keyring = new NoKeyring();
        ProfileCrypto.KeyStore = keyring;

        SavedLoginProtection.Apply(Loaded(), Path_, _dir, _said.Add, inUse: null);
        SavedLoginProtection.Apply(Loaded(), Path_, _dir, _said.Add, inUse: null);   // the next start

        var line = Assert.Single(_said);
        Assert.Contains("no keyring answered", line);
        Assert.Contains("keep working", line);
        var store = Loaded();
        Assert.True(store.HasOlderFormatLogins);
        Assert.Equal("hunter2", store.GetPassword(store.Profiles[0]));

        // A different reason is news, and is said.
        keyring.Reason = "secret-tool is not installed or the keyring did not answer";
        ProfileCrypto.KeyStore = keyring;
        SavedLoginProtection.Apply(Loaded(), Path_, _dir, _said.Add, inUse: null);
        Assert.Equal(2, _said.Count);
    }

    [Fact]
    public void With_nothing_saved_the_old_way_the_keystore_is_not_asked_at_startup()
    {
        var keyring = new NoKeyring();
        ProfileCrypto.KeyStore = keyring;
        var store = new ProfileStore();
        store.Add("No password", "eaccess.play.net", 7900, "ACCOUNT", "", true, "DR", "Renucci");

        var task = SavedLoginProtection.Start(store, Path_, _dir, _said.Add);

        Assert.True(task.IsCompleted);
        Assert.Empty(_said);
    }
}
