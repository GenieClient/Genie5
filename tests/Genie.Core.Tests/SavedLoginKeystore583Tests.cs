using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Genie.Core.Profiles;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>These tests swap the process-wide keystore, so they run alone.</summary>
[CollectionDefinition("Keystore", DisableParallelization = true)]
public sealed class KeystoreCollection { }

/// <summary>
/// Saved logins are encrypted under a key the operating system's keystore
/// holds, not one made from the machine name (public #583).
/// </summary>
[Collection("Keystore")]
public sealed class SavedLoginKeystore583Tests : IDisposable
{
    private readonly ICredentialKeyStore? _before = ProfileCrypto.KeyStore;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "g5-keystore-" + Guid.NewGuid().ToString("N"));

    public SavedLoginKeystore583Tests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        ProfileCrypto.KeyStore = _before;
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    private sealed class FakeStore : ICredentialKeyStore
    {
        public byte[]? Key;
        public KeyLookup? Forced;
        public bool RefuseWrites;
        public int Writes;
        public string Name => "the test keystore";

        public KeyLookup TryRead(out byte[]? key, out string? reason)
        {
            key = null;
            reason = null;
            if (Forced == KeyLookup.Unavailable) { reason = "no keyring answered"; return KeyLookup.Unavailable; }
            if (Key is null) return KeyLookup.NotFound;
            key = (byte[])Key.Clone();
            return KeyLookup.Found;
        }

        public bool TryWrite(byte[] key, out string? reason)
        {
            Writes++;
            if (RefuseWrites) { reason = "the keyring refused"; return false; }
            Key = (byte[])key.Clone();
            reason = null;
            return true;
        }
    }

    private string WriteOldFormatProfiles(string password)
    {
        // What a release before 5.3 left on disk: no keystore, bare base64.
        ProfileCrypto.KeyStore = null;
        var path = Path.Combine(_dir, "profiles.json");
        var store = new ProfileStore();
        store.Add("Old", "eaccess.play.net", 7900, "ACCOUNT", password, true, "DR", "Renucci");
        Assert.True(store.Save(path));
        Assert.DoesNotContain(ProfileCrypto.KeystoreTag, File.ReadAllText(path));
        return path;
    }

    [Fact]
    public void A_new_password_is_sealed_with_the_keystore_key()
    {
        var keystore = new FakeStore();
        ProfileCrypto.KeyStore = keystore;

        var sealedText = ProfileCrypto.Encrypt("hunter2");

        Assert.StartsWith(ProfileCrypto.KeystoreTag, sealedText);
        Assert.Equal(1, keystore.Writes);
        Assert.Equal(32, keystore.Key!.Length);
        Assert.Equal("hunter2", ProfileCrypto.Decrypt(sealedText));
    }

    [Fact]
    public void The_key_is_made_once_and_found_again_by_the_next_run()
    {
        var keystore = new FakeStore();
        ProfileCrypto.KeyStore = keystore;
        var sealedText = ProfileCrypto.Encrypt("hunter2");

        ProfileCrypto.KeyStore = keystore;   // a later run: nothing remembered but the keystore

        Assert.Equal("hunter2", ProfileCrypto.Decrypt(sealedText));
        Assert.Equal(1, keystore.Writes);
    }

    [Fact]
    public void An_old_format_profile_file_is_moved_to_the_keystore_key_and_still_opens()
    {
        var path = WriteOldFormatProfiles("hunter2");

        ProfileCrypto.KeyStore = new FakeStore();
        var store = new ProfileStore();
        store.Load(path);
        Assert.True(store.HasOlderFormatLogins);
        Assert.Equal("hunter2", store.GetPassword(store.Profiles[0]));   // readable before the move

        Assert.Equal(1, store.UpgradeSavedLogins());
        Assert.True(store.Save(path));

        var again = new ProfileStore();
        again.Load(path);
        Assert.False(again.HasOlderFormatLogins);
        Assert.StartsWith(ProfileCrypto.KeystoreTag, again.Profiles[0].EncryptedPassword);
        Assert.Equal("hunter2", again.GetPassword(again.Profiles[0]));
        Assert.Equal(0, again.UpgradeSavedLogins());
    }

    [Fact]
    public void With_no_usable_keystore_the_old_value_is_kept_and_keeps_working()
    {
        var path = WriteOldFormatProfiles("hunter2");
        var keystore = new FakeStore { Forced = KeyLookup.Unavailable };
        ProfileCrypto.KeyStore = keystore;

        var store = new ProfileStore();
        store.Load(path);
        var before = store.Profiles[0].EncryptedPassword;

        Assert.Equal(0, store.UpgradeSavedLogins());
        Assert.Equal(before, store.Profiles[0].EncryptedPassword);
        Assert.Equal("hunter2", store.GetPassword(store.Profiles[0]));
        Assert.Contains("no keyring answered", ProfileStore.KeystoreUnavailableReason);
        // Unavailable is not "no key yet": a key must never be written over one
        // this look could not reach.
        Assert.Equal(0, keystore.Writes);
        // A password saved now still has to be readable later.
        var saved = ProfileCrypto.Encrypt("another");
        Assert.True(ProfileCrypto.IsLegacy(saved));
        Assert.Equal("another", ProfileCrypto.Decrypt(saved));
    }

    [Fact]
    public void A_keystore_that_refuses_the_new_key_leaves_the_old_format_in_use()
    {
        ProfileCrypto.KeyStore = new FakeStore { RefuseWrites = true };

        var saved = ProfileCrypto.Encrypt("hunter2");

        Assert.True(ProfileCrypto.IsLegacy(saved));
        Assert.Equal("hunter2", ProfileCrypto.Decrypt(saved));
        Assert.Contains("refused", ProfileStore.KeystoreUnavailableReason);
    }

    [Fact]
    public void A_key_of_the_wrong_size_is_not_used()
    {
        ProfileCrypto.KeyStore = new FakeStore { Key = new byte[5] };

        Assert.False(ProfileStore.PrepareKeystore());
        Assert.Contains("wrong size", ProfileStore.KeystoreUnavailableReason);
    }

    [Fact]
    public void A_password_sealed_under_a_key_that_is_gone_reads_as_empty_and_does_not_throw()
    {
        ProfileCrypto.KeyStore = new FakeStore();
        var sealedText = ProfileCrypto.Encrypt("hunter2");

        ProfileCrypto.KeyStore = new FakeStore();                       // a different key
        Assert.Equal("", ProfileCrypto.Decrypt(sealedText));

        ProfileCrypto.KeyStore = new FakeStore { Forced = KeyLookup.Unavailable };
        Assert.Equal("", ProfileCrypto.Decrypt(sealedText));
    }

    [Fact]
    public void An_old_value_that_does_not_open_is_left_alone()
    {
        ProfileCrypto.KeyStore = new FakeStore();
        var unreadable = Convert.ToBase64String(new byte[40]);   // old layout, wrong key

        Assert.False(ProfileCrypto.TryUpgrade(unreadable, out var upgraded));
        Assert.Equal(unreadable, upgraded);
    }

    // ── Windows ────────────────────────────────────────────────────────────

    [Fact]
    public void Windows_wraps_the_key_so_the_file_does_not_hold_it()
    {
        if (!OperatingSystem.IsWindows()) return;
        var keystore = new WindowsDpapiKeyStore(Path.Combine(_dir, "Keys"));
        Assert.Equal(KeyLookup.NotFound, keystore.TryRead(out _, out _));

        var key = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();
        Assert.True(keystore.TryWrite(key, out var why), why);

        Assert.Equal(KeyLookup.Found, keystore.TryRead(out var read, out _));
        Assert.Equal(key, read);
        var onDisk = File.ReadAllBytes(Path.Combine(_dir, "Keys", "saved-logins.key"));
        Assert.True(onDisk.AsSpan().IndexOf(key) < 0, "the key file holds the key unwrapped");
    }

    [Fact]
    public void Windows_does_not_write_over_a_key_that_is_already_there()
    {
        if (!OperatingSystem.IsWindows()) return;
        var keystore = new WindowsDpapiKeyStore(_dir);
        var first = Enumerable.Repeat((byte)1, 32).ToArray();
        Assert.True(keystore.TryWrite(first, out _));

        Assert.True(keystore.TryWrite(Enumerable.Repeat((byte)2, 32).ToArray(), out _));

        Assert.Equal(KeyLookup.Found, keystore.TryRead(out var read, out _));
        Assert.Equal(first, read);
    }

    [Fact]
    public void Windows_reports_a_key_file_it_cannot_open_and_leaves_it_in_place()
    {
        if (!OperatingSystem.IsWindows()) return;
        var file = Path.Combine(_dir, "saved-logins.key");
        var foreign = Encoding.UTF8.GetBytes("wrapped by another account");
        File.WriteAllBytes(file, foreign);
        ProfileCrypto.KeyStore = new WindowsDpapiKeyStore(_dir);

        Assert.False(ProfileStore.PrepareKeystore());

        Assert.Contains("cannot be opened", ProfileStore.KeystoreUnavailableReason);
        Assert.Equal(foreign, File.ReadAllBytes(file));
    }

    // ── macOS and Linux: the system tools, driven through a stand-in ───────

    private sealed class Tool
    {
        public readonly List<(string File, string[] Args, string? Input)> Calls = new();
        public Func<string[], string?, ToolResult?> Answer = (_, _) => new ToolResult(0, "", "");

        public ToolResult? Run(string file, IReadOnlyList<string> arguments, string? input)
        {
            Calls.Add((file, arguments.ToArray(), input));
            return Answer(arguments.ToArray(), input);
        }
    }

    private const string Hex = "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F";

    [Fact]
    public void Mac_reads_the_key_from_the_keychain()
    {
        var tool = new Tool { Answer = (_, _) => new ToolResult(0, Hex + "\n", "") };
        var keystore = new MacKeychainKeyStore(tool.Run);

        Assert.Equal(KeyLookup.Found, keystore.TryRead(out var key, out _));

        Assert.Equal(Convert.FromHexString(Hex), key);
        Assert.Equal(MacKeychainKeyStore.Tool, tool.Calls[0].File);
        Assert.Contains("find-generic-password", tool.Calls[0].Args);
    }

    [Fact]
    public void Mac_tells_a_missing_item_from_a_keychain_that_refused()
    {
        var missing = new MacKeychainKeyStore(new Tool { Answer = (_, _) => new ToolResult(44, "", "could not be found") }.Run);
        Assert.Equal(KeyLookup.NotFound, missing.TryRead(out _, out _));

        var refused = new MacKeychainKeyStore(new Tool { Answer = (_, _) => new ToolResult(51, "", "User interaction is not allowed.") }.Run);
        Assert.Equal(KeyLookup.Unavailable, refused.TryRead(out _, out var why));
        Assert.Contains("User interaction is not allowed", why);

        var silent = new MacKeychainKeyStore(new Tool { Answer = (_, _) => null }.Run);
        Assert.Equal(KeyLookup.Unavailable, silent.TryRead(out _, out _));
    }

    [Fact]
    public void Mac_hands_the_key_to_the_tool_on_its_input_never_on_its_command_line()
    {
        var tool = new Tool();
        var keystore = new MacKeychainKeyStore(tool.Run);

        Assert.True(keystore.TryWrite(Convert.FromHexString(Hex), out _));

        var call = Assert.Single(tool.Calls);
        Assert.Equal(new[] { "-i" }, call.Args);
        Assert.Contains(Hex, call.Input);
        Assert.Contains("add-generic-password", call.Input);
    }

    [Fact]
    public void Linux_reads_the_key_from_the_keyring()
    {
        var tool = new Tool { Answer = (_, _) => new ToolResult(0, Hex, "") };
        var keystore = new LinuxSecretServiceKeyStore(tool.Run);

        Assert.Equal(KeyLookup.Found, keystore.TryRead(out var key, out _));

        Assert.Equal(Convert.FromHexString(Hex), key);
        Assert.Equal("lookup", tool.Calls[0].Args[0]);
    }

    [Fact]
    public void Linux_tells_no_item_from_no_keyring_and_from_no_tool()
    {
        var empty = new LinuxSecretServiceKeyStore(new Tool { Answer = (_, _) => new ToolResult(1, "", "") }.Run);
        Assert.Equal(KeyLookup.NotFound, empty.TryRead(out _, out _));

        var noKeyring = new LinuxSecretServiceKeyStore(new Tool
        {
            Answer = (_, _) => new ToolResult(1, "", "secret-tool: Cannot autolaunch D-Bus without X11 $DISPLAY\n"),
        }.Run);
        Assert.Equal(KeyLookup.Unavailable, noKeyring.TryRead(out _, out var why));
        Assert.Contains("D-Bus", why);

        var noTool = new LinuxSecretServiceKeyStore(new Tool { Answer = (_, _) => null }.Run);
        Assert.Equal(KeyLookup.Unavailable, noTool.TryRead(out _, out var whyNot));
        Assert.Contains("secret-tool", whyNot);
    }

    [Fact]
    public void Linux_hands_the_key_to_the_tool_on_its_input_never_on_its_command_line()
    {
        var tool = new Tool();
        var keystore = new LinuxSecretServiceKeyStore(tool.Run);

        Assert.True(keystore.TryWrite(Convert.FromHexString(Hex), out _));

        var call = Assert.Single(tool.Calls);
        Assert.Equal("store", call.Args[0]);
        Assert.DoesNotContain(call.Args, a => a.Contains(Hex));
        Assert.Equal(Hex, call.Input);
    }

    [Fact]
    public void With_no_keyring_on_Linux_saved_logins_stay_in_the_old_format()
    {
        var tool = new Tool { Answer = (_, _) => new ToolResult(1, "", "secret-tool: no keyring\n") };
        ProfileCrypto.KeyStore = new LinuxSecretServiceKeyStore(tool.Run);

        var saved = ProfileCrypto.Encrypt("hunter2");

        Assert.True(ProfileCrypto.IsLegacy(saved));
        Assert.Equal("hunter2", ProfileCrypto.Decrypt(saved));
        Assert.DoesNotContain(tool.Calls, c => c.Args[0] == "store");
    }

    [Fact]
    public void A_tool_that_is_not_there_is_reported_not_thrown()
    {
        Assert.Null(KeystoreTool.Run("genie-no-such-keystore-tool-583", Array.Empty<string>(), null));
    }
}
