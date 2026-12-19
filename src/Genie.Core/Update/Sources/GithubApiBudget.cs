using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace Genie.Core.Update.Sources;

/// <summary>
/// Keeps Genie's anonymous GitHub API use inside the 60-an-hour allowance
/// GitHub gives each public IP address (shared with every other program and
/// person on the same connection).
///
/// <para><b>Conditional requests.</b> Every <c>api.github.com</c> listing is
/// cached with its <c>ETag</c>; the next fetch of the same URL sends
/// <c>If-None-Match</c>, and GitHub answers an unchanged listing with
/// <c>304 Not Modified</c> — which does NOT count against the rate limit. So
/// re-checking a feed that has not changed is free, across restarts when a
/// <see cref="CacheDirectory"/> is set.</para>
///
/// <para><b>Back-off.</b> Once GitHub says the allowance is spent
/// (<c>X-RateLimit-Remaining: 0</c>, or a 403/429 rate-limit answer), every
/// further API request is refused locally until the reset time GitHub gave,
/// instead of spending more requests on certain failures. The deadline is
/// written to the cache directory so other running Genie windows honour it
/// too.</para>
/// </summary>
public static class GithubApiBudget
{
    /// <summary>When GitHub refuses without saying when the window resets.</summary>
    internal static readonly TimeSpan UnknownResetBackoff = TimeSpan.FromMinutes(15);

    private const string LimitFileName = "rate-limit.txt";

    private static readonly object Gate = new();
    private static readonly ConcurrentDictionary<string, (string ETag, string Body)> Memory = new();
    private static string?          _cacheDirectory;
    private static DateTimeOffset?  _limitedUntil;

    /// <summary>Test seam: the clock the back-off reads.</summary>
    internal static Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

    /// <summary>
    /// Where listings and the back-off deadline persist. Null keeps them in
    /// memory only (one process, lost on exit). The host sets this once at
    /// startup.
    /// </summary>
    public static string? CacheDirectory
    {
        get { lock (Gate) return _cacheDirectory; }
        set
        {
            lock (Gate)
            {
                _cacheDirectory = string.IsNullOrWhiteSpace(value) ? null : value;
                if (_cacheDirectory is not null)
                {
                    try { Directory.CreateDirectory(_cacheDirectory); }
                    catch { _cacheDirectory = null; }
                }
            }
        }
    }

    /// <summary>True for a request that spends the anonymous API allowance.
    /// Downloads from <c>raw.githubusercontent.com</c> / release-asset hosts
    /// do not.</summary>
    public static bool IsApiRequest(Uri? uri) =>
        uri is { IsAbsoluteUri: true }
        && uri.IdnHost.Equals("api.github.com", StringComparison.OrdinalIgnoreCase);

    /// <summary>True while GitHub's allowance is known to be spent;
    /// <paramref name="until"/> is when it resets.</summary>
    public static bool IsLimited(out DateTimeOffset until)
    {
        lock (Gate)
        {
            var deadline = _limitedUntil;
            var persisted = ReadPersistedDeadline();
            if (persisted is { } p && (deadline is null || p > deadline)) deadline = p;

            if (deadline is { } d && d > Now())
            {
                _limitedUntil = d;
                until = d;
                return true;
            }
            _limitedUntil = null;
            until = default;
            return false;
        }
    }

    /// <summary>Record that GitHub refused for rate-limit reasons. A null
    /// <paramref name="reset"/> (the caller could not read GitHub's reset
    /// header — Velopack's check, for one) backs off for
    /// <see cref="UnknownResetBackoff"/>.</summary>
    public static void NoteLimited(DateTimeOffset? reset = null)
    {
        var until = reset is { } r && r > Now() ? r : Now() + UnknownResetBackoff;
        lock (Gate)
        {
            if (_limitedUntil is { } existing && existing >= until) return;
            _limitedUntil = until;
            var dir = _cacheDirectory;
            if (dir is null) return;
            try
            {
                File.WriteAllText(Path.Combine(dir, LimitFileName),
                    until.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture));
            }
            catch { /* best effort — the in-memory deadline still holds */ }
        }
    }

    /// <summary>Read GitHub's rate-limit headers off an API response and
    /// start the back-off when the allowance is spent.</summary>
    internal static void Observe(HttpResponseMessage response)
    {
        var remaining = Header(response, "X-RateLimit-Remaining");
        var reset     = Header(response, "X-RateLimit-Reset");
        DateTimeOffset? resetAt = long.TryParse(reset, NumberStyles.Integer, CultureInfo.InvariantCulture, out var secs)
            ? DateTimeOffset.FromUnixTimeSeconds(secs)
            : null;

        var refused = response.StatusCode is HttpStatusCode.TooManyRequests
                   || (response.StatusCode is HttpStatusCode.Forbidden && remaining == "0");
        if (refused || remaining == "0")
        {
            // A 200 carrying "0 remaining" was the last free request: the
            // next one would fail, so stop now. Retry-After wins when present.
            if (response.Headers.RetryAfter?.Delta is { } delta) resetAt = Now() + delta;
            NoteLimited(resetAt);
        }
    }

    /// <summary>The cached ETag + body for <paramref name="url"/>, if any.</summary>
    internal static bool TryGetCached(string url, out string etag, out string body)
    {
        if (Memory.TryGetValue(url, out var hit))
        {
            (etag, body) = hit;
            return true;
        }

        var dir = CacheDirectory;
        if (dir is not null)
        {
            try
            {
                var key = Key(url);
                var etagPath = Path.Combine(dir, key + ".etag");
                var bodyPath = Path.Combine(dir, key + ".json");
                if (File.Exists(etagPath) && File.Exists(bodyPath))
                {
                    etag = File.ReadAllText(etagPath).Trim();
                    body = File.ReadAllText(bodyPath);
                    if (etag.Length > 0)
                    {
                        Memory[url] = (etag, body);
                        return true;
                    }
                }
            }
            catch { /* unreadable cache = no cache */ }
        }

        etag = body = "";
        return false;
    }

    /// <summary>Remember a 200 listing so the next fetch can be conditional.</summary>
    internal static void Store(string url, string? etag, string body)
    {
        if (string.IsNullOrWhiteSpace(etag)) return;
        Memory[url] = (etag, body);

        var dir = CacheDirectory;
        if (dir is null) return;
        try
        {
            var key = Key(url);
            // Body first: a reader that finds an .etag always finds its body.
            File.WriteAllText(Path.Combine(dir, key + ".json"), body);
            File.WriteAllText(Path.Combine(dir, key + ".etag"), etag);
        }
        catch { /* best effort */ }
    }

    /// <summary>Test seam: forget everything (memory only; the directory is
    /// the caller's).</summary>
    internal static void ResetForTests()
    {
        lock (Gate)
        {
            Memory.Clear();
            _limitedUntil   = null;
            _cacheDirectory = null;
            Now             = () => DateTimeOffset.UtcNow;
        }
    }

    private static DateTimeOffset? ReadPersistedDeadline()
    {
        var dir = _cacheDirectory;
        if (dir is null) return null;
        try
        {
            var path = Path.Combine(dir, LimitFileName);
            if (!File.Exists(path)) return null;
            return long.TryParse(File.ReadAllText(path).Trim(), NumberStyles.Integer,
                                 CultureInfo.InvariantCulture, out var secs)
                ? DateTimeOffset.FromUnixTimeSeconds(secs)
                : null;
        }
        catch { return null; }
    }

    private static string? Header(HttpResponseMessage r, string name) =>
        r.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault()?.Trim() : null;

    private static string Key(string url) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(url)))[..32].ToLowerInvariant();
}
