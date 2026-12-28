using System.Runtime.CompilerServices;
using Genie.Core.Profiles;

namespace Genie.App.HeadlessTests;

/// <summary>
/// Saving or reading a password would otherwise reach the real keystore of
/// whoever runs the tests: a key file in their profile on Windows, a Keychain
/// or keyring item elsewhere. Every test run gets a keystore that lives in
/// memory instead, set before any test starts.
/// </summary>
internal static class NoRealKeystore
{
    [ModuleInitializer]
    internal static void Use() => ProfileCrypto.KeyStore = new MemoryCredentialKeyStore();
}
