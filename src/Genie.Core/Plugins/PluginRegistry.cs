using System.Text.Json;
using System.Text.Json.Serialization;
using Genie.Core.Update.Sources;

namespace Genie.Core.Plugins;

/// <summary>
/// One plugin the curated registry lists, pinned to a release: the version
/// (the release tag) and the SHA-256 of the DLL that release must contain
/// (public #582).
/// </summary>
public sealed record PluginRegistryEntry(
    string Owner,
    string Repo,
    string Name,
    string AssetPattern,
    string Version,
    string Sha256);

/// <summary>
/// The curated plugin registry: a <c>registry.json</c> in a repository the
/// project controls. A merge there is the trust decision; this class only
/// reads the result.
///
/// <para>Schema (version 1):</para>
/// <code>
/// { "version": 1,
///   "plugins": [
///     { "owner": "…", "repo": "…", "name": "…", "assetPattern": "Plugin.dll",
///       "release": { "version": "v1.2.0", "sha256": "64 hex digits" } } ] }
/// </code>
///
/// <para>An entry without a usable <c>release</c> (no tag, or a hash that is
/// not 64 hex digits) is listed but not pinned, and is left out: a plugin is
/// only ever treated as from the registry when there is a hash to hold it to.</para>
/// </summary>
public sealed class PluginRegistry
{
    public static readonly PluginRegistry Empty = new(Array.Empty<PluginRegistryEntry>());

    private readonly IReadOnlyList<PluginRegistryEntry> _entries;

    public PluginRegistry(IReadOnlyList<PluginRegistryEntry> entries) => _entries = entries;

    public IReadOnlyList<PluginRegistryEntry> Entries => _entries;

    public PluginRegistryEntry? Find(string owner, string repo)
        => _entries.FirstOrDefault(e =>
               e.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase)
            && e.Repo.Equals(repo, StringComparison.OrdinalIgnoreCase));

    /// <summary>True for 64 hex digits.</summary>
    public static bool IsSha256(string? text)
        => text is { Length: 64 } && text.All(Uri.IsHexDigit);

    /// <summary>Reads a registry file. Throws <see cref="JsonException"/> on
    /// text that is not the registry's shape.</summary>
    public static PluginRegistry Parse(string json)
    {
        var file = JsonSerializer.Deserialize<RawFile>(json, Options)
                   ?? throw new JsonException("The plugin registry is empty.");
        var entries = new List<PluginRegistryEntry>();
        foreach (var raw in file.Plugins ?? new())
        {
            var owner = raw.Owner?.Trim() ?? "";
            var repo  = raw.Repo?.Trim() ?? "";
            var version = raw.Release?.Version?.Trim() ?? "";
            var sha = raw.Release?.Sha256?.Trim() ?? "";
            if (owner.Length == 0 || repo.Length == 0 || version.Length == 0 || !IsSha256(sha)) continue;
            entries.Add(new PluginRegistryEntry(
                owner, repo,
                string.IsNullOrWhiteSpace(raw.Name) ? repo : raw.Name.Trim(),
                string.IsNullOrWhiteSpace(raw.AssetPattern) ? repo + ".dll" : raw.AssetPattern.Trim(),
                version,
                sha.ToLowerInvariant()));
        }
        return new PluginRegistry(entries);
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed class RawFile
    {
        public int Version { get; set; }
        public List<RawPlugin>? Plugins { get; set; }
    }

    private sealed class RawPlugin
    {
        public string? Owner { get; set; }
        public string? Repo { get; set; }
        public string? Name { get; set; }
        public string? AssetPattern { get; set; }
        public RawRelease? Release { get; set; }
    }

    private sealed class RawRelease
    {
        public string? Version { get; set; }
        [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
    }
}

/// <summary>
/// Fetches the registry and keeps it for a few minutes, so adding a source
/// and installing it do not fetch twice.
///
/// <para>A registry that is not there (the repository or the file is missing)
/// reads as empty: no plugin is from the registry, and every source is a
/// community one. A registry that could not be reached, or does not parse,
/// throws, so an install that depends on a pin fails rather than quietly
/// becoming an unpinned one.</para>
/// </summary>
public sealed class PluginRegistryClient
{
    public const string DefaultUrl =
        "https://raw.githubusercontent.com/GenieClient/plugin-registry/main/registry.json";

    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(10);

    /// <summary>The client the app uses.</summary>
    public static PluginRegistryClient Shared { get; set; } = new();

    private readonly Func<CancellationToken, Task<string?>> _fetch;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private PluginRegistry? _cached;
    private DateTimeOffset _cachedAt;

    /// <param name="fetch">Returns the registry's text, or null when there is
    /// no registry. Tests pass their own.</param>
    public PluginRegistryClient(Func<CancellationToken, Task<string?>>? fetch = null,
                                Func<DateTimeOffset>? now = null)
    {
        _fetch = fetch ?? FetchDefault;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public async Task<PluginRegistry> GetAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_cached is not null && _now() - _cachedAt < KeepFor) return _cached;
            var json = await _fetch(ct).ConfigureAwait(false);
            _cached = json is null ? PluginRegistry.Empty : PluginRegistry.Parse(json);
            _cachedAt = _now();
            return _cached;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PluginRegistryEntry?> FindAsync(string owner, string repo, CancellationToken ct = default)
        => (await GetAsync(ct).ConfigureAwait(false)).Find(owner, repo);

    /// <summary>
    /// Marks a newly added plugin source as the registry's or the user's own.
    /// A listed plugin takes the registry's name and asset pattern, so the
    /// file that will be held to the pin is the one the registry means. False
    /// with <paramref name="registryFault"/> set when the registry could not
    /// be read: the source is then the user's own, and the caller says so.
    /// </summary>
    public async Task<(bool FromRegistry, string? RegistryFault)> ClassifyAsync(
        Update.FeedEntry entry, CancellationToken ct = default)
    {
        PluginRegistryEntry? listed;
        try { listed = await FindAsync(entry.Owner, entry.Repo, ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException
                                       or System.Text.Json.JsonException or InvalidOperationException)
        {
            entry.Source = Update.FeedEntry.SourceCommunity;
            return (false, ex.Message);
        }

        if (listed is null)
        {
            entry.Source = Update.FeedEntry.SourceCommunity;
            return (false, null);
        }
        entry.Source       = Update.FeedEntry.SourceRegistry;
        entry.Name         = listed.Name;
        entry.AssetPattern = listed.AssetPattern;
        return (true, null);
    }

    private static readonly Lazy<HttpClient> Http = new(GithubHttp.CreateClient);

    private static Task<string?> FetchDefault(CancellationToken ct)
        => GithubHttp.GetApiStringAsync(Http.Value, DefaultUrl, allowNotFound: true, ct);
}
