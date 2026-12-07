using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Genie.Core.Update;
using Genie.Core.Update.Sources;
using Genie.Core.Update.Updaters;
using Xunit;

namespace Genie.Core.Tests;

/// <summary>
/// A check that never got an answer must come back <c>Failed</c> — not as a
/// quiet "no update", which the Updates dialog used to print as "Core is up
/// to date." while GitHub was answering 403 rate limit exceeded.
/// </summary>
public class UpdateCheckFailureTests
{
    // The exact text Velopack's GithubSource surfaced in the field report.
    private const string VelopackRateLimitText =
        "Response status code does not indicate success: 403 (rate limit exceeded).";

    [Fact]
    public void RateLimit_403_text_is_recognised_and_explained()
    {
        var ex = new HttpRequestException(VelopackRateLimitText, null, HttpStatusCode.Forbidden);

        Assert.True(UpdateCheckFailure.IsRateLimited(ex));
        Assert.Equal(UpdateCheckFailure.RateLimitedMessage, UpdateCheckFailure.Describe(ex));
    }

    [Fact]
    public void RateLimit_is_found_on_an_inner_exception()
    {
        var ex = new InvalidOperationException("check failed", new Exception(VelopackRateLimitText));
        Assert.True(UpdateCheckFailure.IsRateLimited(ex));
    }

    [Fact]
    public void Http_429_counts_as_rate_limited()
    {
        var ex = new HttpRequestException("Too many", null, HttpStatusCode.TooManyRequests);
        Assert.True(UpdateCheckFailure.IsRateLimited(ex));
    }

    [Fact]
    public void Other_failures_keep_their_own_message()
    {
        var ex = new HttpRequestException("No such host is known.");

        Assert.False(UpdateCheckFailure.IsRateLimited(ex));
        Assert.Contains("No such host is known.", UpdateCheckFailure.Describe(ex));
    }

    [Fact]
    public void ToResult_is_failed_and_never_offers_an_update()
    {
        var r = UpdateCheckFailure.ToResult(new Exception(VelopackRateLimitText));

        Assert.True(r.Failed);
        Assert.False(r.UpdateAvailable);
        Assert.Equal(UpdateCheckFailure.RateLimitedMessage, r.LatestVersion);
    }

    [Fact]
    public async Task PluginUpdater_reports_a_throwing_source_as_failed()
    {
        var dir = Path.Combine(Path.GetTempPath(), "genie-ucf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var feed    = new FeedEntry { Id = "p", Name = "Plugin_Test", Owner = "o", Repo = "r" };
            var updater = new PluginUpdater(feed, new ThrowingSource(), dir);

            var r = await updater.CheckAsync();

            Assert.True(r.Failed);
            Assert.False(r.UpdateAvailable);
            Assert.Equal(UpdateCheckFailure.RateLimitedMessage, r.LatestVersion);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void A_normal_result_is_not_failed_by_default()
    {
        Assert.False(new UpdateCheckResult(false, "1.0.0", "Up to date.").Failed);
    }

    private sealed class ThrowingSource : IReleaseSource
    {
        public string Description => "throwing";

        public Task<ReleaseInfo?> GetLatestReleaseAsync(string channel = "stable", CancellationToken ct = default)
            => throw new HttpRequestException(VelopackRateLimitText, null, HttpStatusCode.Forbidden);

        public Task<byte[]> DownloadAssetAsync(ReleaseAsset asset, CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
