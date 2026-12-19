using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>Tests that touch <see cref="GithubApiBudget"/>'s process-wide
/// state run one class at a time.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class GithubApiBudgetCollection
{
    public const string Name = "GithubApiBudget";
}

/// <summary>
/// Update checks are anonymous, and GitHub allows 60 anonymous API requests an
/// hour per public IP — shared with everything else on the connection. These
/// pin the two things that keep Genie's share small: an unchanged listing is
/// re-fetched conditionally (a 304 is free), and once GitHub says the allowance
/// is spent nothing more is sent until it resets.
/// </summary>
[Collection(GithubApiBudgetCollection.Name)]
public sealed class GithubApiBudgetTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "g5-budget-" + Guid.NewGuid().ToString("N"));

    public GithubApiBudgetTests() => GithubApiBudget.ResetForTests();

    public void Dispose()
    {
        GithubApiBudget.ResetForTests();
        try { Directory.Delete(_dir, recursive: true); } catch { }
    }

    /// <summary>Scripted replies in order, recording each request's If-None-Match.</summary>
    private sealed class ScriptedNet : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _replies = new();
        public List<string?> IfNoneMatch { get; } = new();
        public int Calls => IfNoneMatch.Count;

        public ScriptedNet Then(Func<HttpResponseMessage> reply) { _replies.Enqueue(reply); return this; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            IfNoneMatch.Add(request.Headers.TryGetValues("If-None-Match", out var v)
                ? string.Join(",", v) : null);
            var r = _replies.Count > 0 ? _replies.Dequeue()() : new HttpResponseMessage(HttpStatusCode.InternalServerError);
            r.RequestMessage = request;
            return Task.FromResult(r);
        }
    }

    private static HttpResponseMessage Ok(string body, string? etag = null, string? remaining = null, long? reset = null)
    {
        var r = new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (etag is not null) r.Headers.TryAddWithoutValidation("ETag", etag);
        if (remaining is not null) r.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", remaining);
        if (reset is not null) r.Headers.TryAddWithoutValidation("X-RateLimit-Reset", reset.Value.ToString());
        return r;
    }

    private static HttpResponseMessage NotModified() => new(HttpStatusCode.NotModified);

    private static HttpResponseMessage RateLimited(long reset)
    {
        var r = new HttpResponseMessage(HttpStatusCode.Forbidden)
            { Content = new StringContent("{\"message\":\"API rate limit exceeded\"}") };
        r.Headers.TryAddWithoutValidation("X-RateLimit-Remaining", "0");
        r.Headers.TryAddWithoutValidation("X-RateLimit-Reset", reset.ToString());
        return r;
    }

    private static string Url(string tag) => $"https://api.github.com/repos/Owner/{tag}/contents/";

    [Fact]
    public async Task Second_fetch_is_conditional_and_a_304_returns_the_cached_listing()
    {
        var net  = new ScriptedNet().Then(() => Ok("[1]", "\"v1\"")).Then(NotModified);
        var http = new HttpClient(net);

        Assert.Equal("[1]", await GithubHttp.GetStringAsync(http, Url("cond")));
        Assert.Equal("[1]", await GithubHttp.GetStringAsync(http, Url("cond")));

        Assert.Null(net.IfNoneMatch[0]);
        Assert.Equal("\"v1\"", net.IfNoneMatch[1]);
    }

    [Fact]
    public async Task A_changed_listing_replaces_the_cached_one()
    {
        var net  = new ScriptedNet()
            .Then(() => Ok("[1]", "\"v1\""))
            .Then(() => Ok("[2]", "\"v2\""))
            .Then(NotModified);
        var http = new HttpClient(net);

        await GithubHttp.GetStringAsync(http, Url("changed"));
        Assert.Equal("[2]", await GithubHttp.GetStringAsync(http, Url("changed")));
        Assert.Equal("[2]", await GithubHttp.GetStringAsync(http, Url("changed")));
        Assert.Equal("\"v2\"", net.IfNoneMatch[2]);
    }

    [Fact]
    public async Task The_cache_survives_a_restart_when_a_directory_is_set()
    {
        GithubApiBudget.CacheDirectory = _dir;
        await GithubHttp.GetStringAsync(new HttpClient(new ScriptedNet().Then(() => Ok("[disk]", "W/\"d1\""))), Url("disk"));

        // "Restart": memory gone, same directory.
        GithubApiBudget.ResetForTests();
        GithubApiBudget.CacheDirectory = _dir;

        var net = new ScriptedNet().Then(NotModified);
        Assert.Equal("[disk]", await GithubHttp.GetStringAsync(new HttpClient(net), Url("disk")));
        Assert.Equal("W/\"d1\"", net.IfNoneMatch[0]);
    }

    [Fact]
    public async Task After_GitHub_refuses_nothing_more_is_sent_until_the_reset()
    {
        var now   = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        GithubApiBudget.Now = () => now;
        var reset = now.AddMinutes(20).ToUnixTimeSeconds();

        var net  = new ScriptedNet().Then(() => RateLimited(reset)).Then(() => Ok("[ok]"));
        var http = new HttpClient(net);

        await Assert.ThrowsAsync<HttpRequestException>(() => GithubHttp.GetStringAsync(http, Url("limit-a")));
        var second = await Assert.ThrowsAsync<HttpRequestException>(() => GithubHttp.GetStringAsync(http, Url("limit-b")));

        Assert.Equal(1, net.Calls);                         // the second was refused locally
        Assert.True(UpdateCheckFailure.IsRateLimited(second));
        Assert.True(GithubApiBudget.IsLimited(out var until));
        Assert.Equal(reset, until.ToUnixTimeSeconds());

        now = now.AddMinutes(21);                           // window reset
        Assert.Equal("[ok]", await GithubHttp.GetStringAsync(http, Url("limit-b")));
        Assert.Equal(2, net.Calls);
    }

    [Fact]
    public async Task A_200_that_spends_the_last_request_starts_the_backoff()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        GithubApiBudget.Now = () => now;

        var net = new ScriptedNet().Then(() => Ok("[last]", remaining: "0", reset: now.AddMinutes(5).ToUnixTimeSeconds()));
        Assert.Equal("[last]", await GithubHttp.GetStringAsync(new HttpClient(net), Url("last")));
        Assert.True(GithubApiBudget.IsLimited(out _));
    }

    [Fact]
    public void The_deadline_is_shared_through_the_cache_directory()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        GithubApiBudget.Now = () => now;
        GithubApiBudget.CacheDirectory = _dir;
        GithubApiBudget.NoteLimited(now.AddMinutes(30));

        // Another Genie window: fresh memory, same directory.
        GithubApiBudget.ResetForTests();
        GithubApiBudget.Now = () => now;
        GithubApiBudget.CacheDirectory = _dir;
        Assert.True(GithubApiBudget.IsLimited(out var until));
        Assert.Equal(now.AddMinutes(30), until);
    }

    [Fact]
    public void An_unknown_reset_backs_off_for_the_default_window()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        GithubApiBudget.Now = () => now;
        GithubApiBudget.NoteLimited();
        Assert.True(GithubApiBudget.IsLimited(out var until));
        Assert.Equal(now + GithubApiBudget.UnknownResetBackoff, until);
    }

    [Fact]
    public async Task Downloads_off_the_API_host_are_never_gated()
    {
        var now = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);
        GithubApiBudget.Now = () => now;
        GithubApiBudget.NoteLimited(now.AddHours(1));

        var net = new ScriptedNet().Then(() => Ok("map"));
        var bytes = await GithubHttp.GetBytesAsync(new HttpClient(net),
            "https://raw.githubusercontent.com/Owner/Repo/HEAD/Map1.xml");
        Assert.Equal("map", Encoding.UTF8.GetString(bytes));
    }
}
