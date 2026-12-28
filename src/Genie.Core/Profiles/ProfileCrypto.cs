using System.Security.Cryptography;
using System.Text;

namespace Genie.Core.Profiles;

/// <summary>
/// AES-256-GCM encryption for saved logins.
///
/// <para>Two formats, told apart by a tag in front of the base64:</para>
/// <list type="bullet">
/// <item><c>k1:</c> + base64(nonce[12] + tag[16] + ciphertext) — the key is 32
/// random bytes held by the operating system's keystore
/// (<see cref="ICredentialKeyStore"/>, public #583).</item>
/// <item>bare base64, same layout — the older format. Its key is a hash of the
/// machine name, which is not a secret, so this is obfuscation only. Still
/// read, so nobody is locked out; written only while no keystore can be used.</item>
/// </list>
///
/// <para>The tag names where the key comes from, so another key source (a
/// passphrase for synced profiles, say) takes a tag of its own and neither
/// existing format changes.</para>
/// </summary>
internal static class ProfileCrypto
{
    internal const string KeystoreTag = "k1:";
    private const int KeyBytes = 32;

    private static readonly byte[] LegacyKey =
        SHA256.HashData(Encoding.UTF8.GetBytes($"Genie5|{Environment.MachineName}|ProfileStore"));

    private static readonly object Gate = new();
    private static ICredentialKeyStore? _store;
    private static bool _storeChosen;
    private static bool _resolved;
    private static byte[]? _key;
    private static string? _unavailable;

    /// <summary>The keystore in use. Null means none: everything stays in the
    /// older format. Tests set this so a run never touches the real keystore;
    /// setting it forgets any key already read.</summary>
    internal static ICredentialKeyStore? KeyStore
    {
        get
        {
            lock (Gate)
            {
                if (!_storeChosen)
                {
                    _store = CredentialKeyStores.ForThisPlatform();
                    _storeChosen = true;
                }
                return _store;
            }
        }
        set
        {
            lock (Gate)
            {
                _store = value;
                _storeChosen = true;
                _resolved = false;
                _key = null;
                _unavailable = null;
            }
        }
    }

    /// <summary>True when the keystore gave up (or took) the key. The first
    /// call asks the keystore, which on Linux and macOS runs a system tool and
    /// may wait on an unlock prompt — call it off the UI thread first.</summary>
    public static bool KeystoreAvailable => ResolveKey() is not null;

    /// <summary>Why the keystore cannot be used, or null when it can.</summary>
    public static string? KeystoreUnavailableReason
    {
        get
        {
            ResolveKey();
            lock (Gate) return _unavailable;
        }
    }

    /// <summary>The keystore's name for messages, or null where there is none.</summary>
    public static string? KeystoreName => KeyStore?.Name;

    /// <summary>True for a saved value in the older machine-name format.</summary>
    public static bool IsLegacy(string? encrypted)
        => !string.IsNullOrEmpty(encrypted)
           && !encrypted.StartsWith(KeystoreTag, StringComparison.Ordinal);

    public static string Encrypt(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext)) return string.Empty;
        return ResolveKey() is { } key
            ? KeystoreTag + Seal(plaintext, key)
            : Seal(plaintext, LegacyKey);
    }

    public static string Decrypt(string encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return string.Empty;
        if (IsLegacy(encrypted)) return Open(encrypted, LegacyKey);
        return ResolveKey() is { } key
            ? Open(encrypted[KeystoreTag.Length..], key)
            : string.Empty;
    }

    /// <summary>Re-encrypts an older-format value under the keystore key.
    /// False, with nothing changed, when the value is not in the older format,
    /// does not open (a renamed machine), or no keystore can be used.</summary>
    public static bool TryUpgrade(string encrypted, out string upgraded)
    {
        upgraded = encrypted;
        if (!IsLegacy(encrypted)) return false;
        if (ResolveKey() is not { } key) return false;
        var plain = Open(encrypted, LegacyKey);
        if (plain.Length == 0) return false;
        upgraded = KeystoreTag + Seal(plain, key);
        return true;
    }

    private static byte[]? ResolveKey()
    {
        lock (Gate)
        {
            if (_resolved) return _key;
            _resolved = true;
            try
            {
                _key = ReadOrCreateKey(KeyStore, out _unavailable);
            }
            catch (Exception ex)
            {
                // A keystore fault must never stop a login from being saved or
                // read; the older format is still there to fall back on.
                _key = null;
                _unavailable = ex.Message;
            }
            return _key;
        }
    }

    private static byte[]? ReadOrCreateKey(ICredentialKeyStore? store, out string? reason)
    {
        if (store is null)
        {
            reason = "this system has no keystore Genie can use";
            return null;
        }

        var found = store.TryRead(out var key, out reason);
        if (found == KeyLookup.NotFound)
        {
            var fresh = RandomNumberGenerator.GetBytes(KeyBytes);
            if (!store.TryWrite(fresh, out reason)) return null;
            // Use what the keystore now holds, not what was handed to it: that
            // proves the key will be there next time, and when two copies of
            // the app start together both end up with the same one.
            found = store.TryRead(out key, out reason);
            if (found == KeyLookup.NotFound) reason = $"{store.Name} did not keep the key";
        }
        if (found != KeyLookup.Found) return null;
        if (key is not { Length: KeyBytes })
        {
            reason = $"{store.Name} holds a key of the wrong size";
            return null;
        }
        reason = null;
        return key;
    }

    private static string Seal(string plaintext, byte[] key)
    {
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var nonce = new byte[AesGcm.NonceByteSizes.MaxSize];  // 12
        var tag   = new byte[AesGcm.TagByteSizes.MaxSize];    // 16
        var cipher = new byte[plain.Length];
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
        aes.Encrypt(nonce, plain, cipher, tag);
        var blob = new byte[nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(nonce, 0, blob, 0, nonce.Length);
        Buffer.BlockCopy(tag,   0, blob, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, blob, nonce.Length + tag.Length, cipher.Length);
        return Convert.ToBase64String(blob);
    }

    private static string Open(string base64, byte[] key)
    {
        try
        {
            var blob  = Convert.FromBase64String(base64);
            var nonce = blob[..12];
            var tag   = blob[12..28];
            var cipher = blob[28..];
            var plain  = new byte[cipher.Length];
            using var aes = new AesGcm(key, AesGcm.TagByteSizes.MaxSize);
            aes.Decrypt(nonce, cipher, tag, plain);
            return Encoding.UTF8.GetString(plain);
        }
        catch { return string.Empty; }
    }

    /// <summary>The older format, for tests that need a fixture written the
    /// way releases before 5.3 wrote it.</summary>
    internal static string EncryptLegacy(string plaintext) => Seal(plaintext, LegacyKey);
}
