using Genie.App.Diagnostics;
using Genie.Core.Profiles;

namespace Genie.App.ViewModels;

/// <summary>
/// Moves saved logins written before 5.3 onto the key the operating system's
/// keystore holds (public #583), once, at startup.
///
/// <para>The keystore is asked on a background thread: on Linux and macOS that
/// runs a system tool and may wait on an unlock prompt, and the window must
/// not wait with it. The profiles themselves are only touched back on the UI
/// thread.</para>
///
/// <para>When no keystore can be used the old values stay as they are and keep
/// working. That is said once, not at every start: the reason is remembered in
/// a small file beside the profiles and the line is shown again only when the
/// reason changes.</para>
/// </summary>
internal static class SavedLoginProtection
{
    internal const string NoticeFileName = "saved-logins-notice.txt";

    public static Task Start(ProfileStore profiles, string profilesPath, string configDir,
                             Action<string> say, Func<Guid?>? inUse = null)
    {
        // Nothing saved the old way: leave the keystore alone until a password
        // is saved or read.
        if (!profiles.HasOlderFormatLogins) return Task.CompletedTask;

        return Task.Run(() =>
        {
            ProfileStore.PrepareKeystore();
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                try { Apply(profiles, profilesPath, configDir, say, inUse?.Invoke()); }
                catch (Exception ex) { ErrorLog.Log("SavedLoginProtection", ex); }
            });
        });
    }

    /// <summary>The UI-thread half: upgrade, save, and say what happened.</summary>
    internal static void Apply(ProfileStore profiles, string profilesPath, string configDir,
                               Action<string> say, Guid? inUse)
    {
        var noticePath = Path.Combine(configDir, NoticeFileName);
        var changed = profiles.UpgradeSavedLogins();
        if (changed > 0)
        {
            var saved = profiles.Save(profilesPath, inUse);
            var what = changed == 1 ? "1 saved login is" : $"{changed} saved logins are";
            say($"[profiles] {what} now protected by {ProfileStore.KeystoreName}."
                + (saved ? "" : " The profile file could not be written just now; the change goes with the next save."));
            try { File.Delete(noticePath); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }

        if (ProfileStore.KeystoreUnavailableReason is not { } reason) return;

        try
        {
            if (File.Exists(noticePath) && File.ReadAllText(noticePath).Trim() == reason) return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }

        say($"[profiles] Saved logins are still stored the older way, with a key made from this "
            + $"computer's name: {reason}. They keep working. This is said once; "
            + "the wiki's Connecting page has the details.");
        try { File.WriteAllText(noticePath, reason); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
