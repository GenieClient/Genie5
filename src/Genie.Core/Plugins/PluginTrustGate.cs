using System.Security.Cryptography;
using Genie.Core.Update;
using Genie.Core.Update.Updaters;

namespace Genie.Core.Plugins;

/// <summary>Where a plugin DLL came from, as far as the local records say.</summary>
public enum PluginProvenance
{
    /// <summary>No update source names this file: dropped in by hand, or a
    /// local development build. Loads as it always has.</summary>
    Unmanaged,
    /// <summary>Installed from a source the user added themselves. No promise
    /// about its bytes.</summary>
    Community,
    /// <summary>Installed from the curated registry, and its bytes hash to the
    /// value the registry pinned.</summary>
    Verified,
    /// <summary>Claims to be the registry's and is not. Never loaded.</summary>
    Refused,
}

/// <summary>The gate's answer for one file.</summary>
public sealed record PluginVerdict(PluginProvenance Provenance, string? Reason = null)
{
    public bool MayLoad => Provenance != PluginProvenance.Refused;
}

/// <summary>Thrown from the load when the gate refuses a file.</summary>
public sealed class PluginRefusedException : Exception
{
    public PluginRefusedException(string reason) : base(reason) { }
}

/// <summary>
/// Decides, each time a plugin DLL is about to be loaded, whether it may be
/// (public #582). The rule is narrow on purpose: refuse a file that CLAIMS to
/// be the curated registry's and is not. A file no source claims is the
/// user's own and loads unchanged; plugin development depends on that.
///
/// <para>What it defends against is a changed or substituted DLL from
/// upstream, or a damaged download. The pin is a local record, so someone who
/// can already write to the user's folders can change both the file and the
/// record; that is outside what this can stop.</para>
/// </summary>
public sealed class PluginTrustGate
{
    private readonly Func<IReadOnlyList<FeedEntry>> _feeds;

    /// <param name="feeds">The plugin sources as they are saved now. Asked at
    /// every load, so an install that has just recorded a new pin is seen.</param>
    public PluginTrustGate(Func<IReadOnlyList<FeedEntry>> feeds) => _feeds = feeds;

    public PluginVerdict Evaluate(string dllPath, Stream file)
    {
        var name = Path.GetFileName(dllPath);
        IReadOnlyList<FeedEntry> feeds;
        try { feeds = _feeds(); }
        catch (Exception ex)
        {
            // Not knowing is not the same as no claim: with the records
            // unreadable a registry plugin could load unchecked.
            return new PluginVerdict(PluginProvenance.Refused,
                $"the plugin sources could not be read ({ex.Message})");
        }

        var claims = feeds.Where(f => Claims(f, name)).ToList();
        var registry = claims.Where(f => f.IsFromRegistry).ToList();
        if (registry.Count == 0)
            return new PluginVerdict(claims.Count > 0 ? PluginProvenance.Community : PluginProvenance.Unmanaged);

        var actual = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        foreach (var feed in registry)
        {
            if (!PluginRegistry.IsSha256(feed.PinnedSha256))
                return new PluginVerdict(PluginProvenance.Refused,
                    $"'{feed.Name}' is a plugin-registry source with no hash on record for this file. " +
                    "Install it again from Help ▸ Check for Updates.");
            if (!string.Equals(feed.PinnedSha256, actual, StringComparison.OrdinalIgnoreCase))
                return new PluginVerdict(PluginProvenance.Refused,
                    $"it is not the file the plugin registry pinned for '{feed.Name}' " +
                    $"{feed.PinnedVersion} (expected SHA-256 {Short(feed.PinnedSha256)}, found {Short(actual)}). " +
                    "Install it again from Help ▸ Check for Updates.");
        }
        return new PluginVerdict(PluginProvenance.Verified);
    }

    /// <summary>True when <paramref name="feed"/> is the source of the file
    /// named <paramref name="fileName"/>: the name its last install wrote, or,
    /// before anything was recorded, the name its asset pattern gives.</summary>
    private static bool Claims(FeedEntry feed, string fileName)
    {
        if (!feed.Kind.Equals("github-releases", StringComparison.OrdinalIgnoreCase)) return false;
        if (feed.InstalledFile.Length > 0)
            return feed.InstalledFile.Equals(fileName, StringComparison.OrdinalIgnoreCase);
        return PluginUpdater.ResolveAssetName(feed.AssetPattern)
            .Equals(fileName, StringComparison.OrdinalIgnoreCase);
    }

    private static string Short(string sha) => sha.Length > 12 ? sha[..12] + "…" : sha;
}
