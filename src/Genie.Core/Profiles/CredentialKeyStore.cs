using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Genie.Core.Runtime;

namespace Genie.Core.Profiles;

/// <summary>What a look in the keystore found.</summary>
internal enum KeyLookup
{
    /// <summary>The key is there and was read.</summary>
    Found,
    /// <summary>The keystore answered and holds no key yet — one may be made.</summary>
    NotFound,
    /// <summary>The keystore could not be asked, or holds something that
    /// cannot be read here. A key must NOT be made: one may exist that this
    /// look could not reach, and writing over it would lose every password
    /// saved under it.</summary>
    Unavailable,
}

/// <summary>
/// Where the key that encrypts saved logins is kept (public #583). The key is
/// 32 random bytes; the operating system's keystore holds it, so the profile
/// file by itself no longer gives up its passwords.
/// </summary>
internal interface ICredentialKeyStore
{
    /// <summary>The keystore's name as the user knows it, for messages.</summary>
    string Name { get; }

    KeyLookup TryRead(out byte[]? key, out string? reason);

    bool TryWrite(byte[] key, out string? reason);
}

internal static class CredentialKeyStores
{
    /// <summary>The keystore for the platform this process runs on, or null
    /// where there is none.</summary>
    public static ICredentialKeyStore? ForThisPlatform()
    {
        if (OperatingSystem.IsWindows())
            return new WindowsDpapiKeyStore(
                Path.Combine(AppPaths.GetUserDataDirectory("Genie5"), "Keys"));
        if (OperatingSystem.IsMacOS()) return new MacKeychainKeyStore();
        if (OperatingSystem.IsLinux()) return new LinuxSecretServiceKeyStore();
        return null;
    }
}

/// <summary>A keystore that lives only as long as the process. For tests, so
/// a test run never touches the real one.</summary>
internal sealed class MemoryCredentialKeyStore : ICredentialKeyStore
{
    private byte[]? _key;
    public string Name => "an in-memory keystore";

    public KeyLookup TryRead(out byte[]? key, out string? reason)
    {
        key = _key is null ? null : (byte[])_key.Clone();
        reason = null;
        return _key is null ? KeyLookup.NotFound : KeyLookup.Found;
    }

    public bool TryWrite(byte[] key, out string? reason)
    {
        _key = (byte[])key.Clone();
        reason = null;
        return true;
    }
}

/// <summary>
/// Windows: the key is wrapped with DPAPI for the current user and kept in a
/// small file. Only that Windows account, on that machine, can unwrap it.
/// crypt32 is called directly so Genie.Core takes no extra package.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsDpapiKeyStore : ICredentialKeyStore
{
    private const int UiForbidden = 0x1;   // CRYPTPROTECT_UI_FORBIDDEN
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Genie5|SavedLogins|v1");

    private readonly string _file;

    public WindowsDpapiKeyStore(string directory)
        => _file = Path.Combine(directory, "saved-logins.key");

    public string Name => "Windows data protection";

    public KeyLookup TryRead(out byte[]? key, out string? reason)
    {
        key = null;
        reason = null;
        byte[] wrapped;
        try
        {
            if (!File.Exists(_file)) return KeyLookup.NotFound;
            wrapped = File.ReadAllBytes(_file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reason = $"{_file} could not be read ({ex.Message})";
            return KeyLookup.Unavailable;
        }

        if (!Transform(wrapped, protect: false, out key, out var error))
        {
            // Not "no key": a key made by another Windows account or on another
            // machine sits here. Leave it — it still opens there.
            reason = $"{_file} cannot be opened by this Windows account ({error})";
            return KeyLookup.Unavailable;
        }
        return KeyLookup.Found;
    }

    public bool TryWrite(byte[] key, out string? reason)
    {
        if (!Transform(key, protect: true, out var wrapped, out var error))
        {
            reason = $"Windows could not protect the key ({error})";
            return false;
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            // CreateNew: a second copy of the app starting at the same moment
            // must not write over the key the first one just made. The caller
            // reads back and uses whichever key is in the file.
            using var stream = new FileStream(_file, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(wrapped!, 0, wrapped!.Length);
            reason = null;
            return true;
        }
        catch (IOException) when (File.Exists(_file))
        {
            reason = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reason = $"{_file} could not be written ({ex.Message})";
            return false;
        }
    }

    private static bool Transform(byte[] input, bool protect, out byte[]? output, out string? error)
    {
        output = null;
        error = null;
        var inHandle = GCHandle.Alloc(input, GCHandleType.Pinned);
        var entropyHandle = GCHandle.Alloc(Entropy, GCHandleType.Pinned);
        try
        {
            var dataIn = new DataBlob { Size = input.Length, Data = inHandle.AddrOfPinnedObject() };
            var entropy = new DataBlob { Size = Entropy.Length, Data = entropyHandle.AddrOfPinnedObject() };
            var ok = protect
                ? CryptProtectData(ref dataIn, null, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out var dataOut)
                : CryptUnprotectData(ref dataIn, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, UiForbidden, out dataOut);
            if (!ok)
            {
                error = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                return false;
            }
            try
            {
                output = new byte[dataOut.Size];
                Marshal.Copy(dataOut.Data, output, 0, dataOut.Size);
            }
            finally
            {
                LocalFree(dataOut.Data);
            }
            return true;
        }
        finally
        {
            inHandle.Free();
            entropyHandle.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Size;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DataBlob dataIn, string? description,
        ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DataBlob dataIn, IntPtr description,
        ref DataBlob entropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob dataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr handle);
}

/// <summary>The result of running a keystore's command-line tool.</summary>
internal readonly record struct ToolResult(int ExitCode, string Output, string Error);

/// <summary>Runs a keystore tool. Returns null when the tool could not be
/// started or did not finish in time. <c>input</c> is written to its standard
/// input, so the key never appears on a command line other users can list.</summary>
internal delegate ToolResult? ToolRunner(string file, IReadOnlyList<string> arguments, string? input);

internal static class KeystoreTool
{
    /// <summary>Long enough for the user to answer an unlock prompt the
    /// keyring may put up.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public static ToolResult? Run(string file, IReadOnlyList<string> arguments, string? input)
    {
        try
        {
            var info = new ProcessStartInfo(file)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (var argument in arguments) info.ArgumentList.Add(argument);

            using var process = Process.Start(info);
            if (process is null) return null;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            if (input is not null) process.StandardInput.Write(input);
            process.StandardInput.Close();

            if (!process.WaitForExit((int)Limit.TotalMilliseconds))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* already gone */ }
                return null;
            }
            process.WaitForExit();   // lets the two readers reach end of stream
            return new ToolResult(process.ExitCode, output.Result, error.Result);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException
                                       or IOException or AggregateException)
        {
            return null;
        }
    }

    public static bool TryParseKey(string text, out byte[]? key)
    {
        key = null;
        try
        {
            var bytes = Convert.FromHexString(text.Trim());
            if (bytes.Length == 0) return false;
            key = bytes;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

/// <summary>
/// macOS: the key is a generic password in the user's login keychain, read and
/// written with the system's own <c>security</c> tool. The write goes through
/// the tool's standard input (<c>security -i</c>), not its arguments.
/// </summary>
internal sealed class MacKeychainKeyStore : ICredentialKeyStore
{
    internal const string Tool = "/usr/bin/security";
    internal const string Service = "Genie 5 saved logins";
    internal const string Account = "genie5";
    private const int ItemNotFound = 44;   // errSecItemNotFound, as the tool reports it

    private readonly ToolRunner _run;

    public MacKeychainKeyStore(ToolRunner? run = null) => _run = run ?? KeystoreTool.Run;

    public string Name => "the macOS Keychain";

    public KeyLookup TryRead(out byte[]? key, out string? reason)
    {
        key = null;
        reason = null;
        var result = _run(Tool, new[] { "find-generic-password", "-a", Account, "-s", Service, "-w" }, null);
        if (result is not { } r)
        {
            reason = "the Keychain did not answer";
            return KeyLookup.Unavailable;
        }
        if (r.ExitCode == ItemNotFound) return KeyLookup.NotFound;
        if (r.ExitCode != 0)
        {
            reason = $"the Keychain refused ({Brief(r.Error, r.ExitCode)})";
            return KeyLookup.Unavailable;
        }
        if (!KeystoreTool.TryParseKey(r.Output, out key))
        {
            reason = "the Keychain item is not a key Genie made";
            return KeyLookup.Unavailable;
        }
        return KeyLookup.Found;
    }

    public bool TryWrite(byte[] key, out string? reason)
    {
        var command = $"add-generic-password -a {Account} -s \"{Service}\" -U -w {Convert.ToHexString(key)}\n";
        var result = _run(Tool, new[] { "-i" }, command);
        if (result is not { } r)
        {
            reason = "the Keychain did not answer";
            return false;
        }
        if (r.ExitCode != 0)
        {
            reason = $"the Keychain refused ({Brief(r.Error, r.ExitCode)})";
            return false;
        }
        reason = null;
        return true;
    }

    internal static string Brief(string error, int exitCode)
    {
        var line = error.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                        .FirstOrDefault();
        return string.IsNullOrEmpty(line) ? $"exit code {exitCode}" : line;
    }
}

/// <summary>
/// Linux: the key is an item in the Secret Service keyring (GNOME Keyring,
/// KWallet's Secret Service, KeePassXC), read and written with
/// <c>secret-tool</c> from libsecret. With no keyring running, or without the
/// tool installed, the lookup reports Unavailable and saved logins stay on the
/// older machine-name key.
/// </summary>
internal sealed class LinuxSecretServiceKeyStore : ICredentialKeyStore
{
    internal const string Tool = "secret-tool";
    private static readonly string[] Attributes = { "application", "genie5", "purpose", "saved-logins" };

    private readonly ToolRunner _run;

    public LinuxSecretServiceKeyStore(ToolRunner? run = null) => _run = run ?? KeystoreTool.Run;

    public string Name => "the system keyring";

    public KeyLookup TryRead(out byte[]? key, out string? reason)
    {
        key = null;
        reason = null;
        var result = _run(Tool, new[] { "lookup" }.Concat(Attributes).ToArray(), null);
        if (result is not { } r)
        {
            reason = "secret-tool is not installed or the keyring did not answer";
            return KeyLookup.Unavailable;
        }
        // No item: exit code 1 and nothing said. Anything said on the error
        // stream is a keyring that could not be reached, which is not "no item".
        if (r.ExitCode != 0 || string.IsNullOrWhiteSpace(r.Output))
        {
            if (string.IsNullOrWhiteSpace(r.Error) && r.ExitCode is 0 or 1) return KeyLookup.NotFound;
            reason = $"no keyring answered ({MacKeychainKeyStore.Brief(r.Error, r.ExitCode)})";
            return KeyLookup.Unavailable;
        }
        if (!KeystoreTool.TryParseKey(r.Output, out key))
        {
            reason = "the keyring item is not a key Genie made";
            return KeyLookup.Unavailable;
        }
        return KeyLookup.Found;
    }

    public bool TryWrite(byte[] key, out string? reason)
    {
        var arguments = new[] { "store", "--label", "Genie 5 saved logins" }.Concat(Attributes).ToArray();
        var result = _run(Tool, arguments, Convert.ToHexString(key));
        if (result is not { } r)
        {
            reason = "secret-tool is not installed or the keyring did not answer";
            return false;
        }
        if (r.ExitCode != 0)
        {
            reason = $"the keyring refused ({MacKeychainKeyStore.Brief(r.Error, r.ExitCode)})";
            return false;
        }
        reason = null;
        return true;
    }
}
