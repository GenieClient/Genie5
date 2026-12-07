using System.Net;

namespace Genie.Core.Update;

/// <summary>
/// Turns the exception a failed update check threw into the one line shown to
/// the user, and builds the matching <see cref="UpdateCheckResult"/> with
/// <see cref="UpdateCheckResult.Failed"/> set — so a check that never got an
/// answer is not reported as "up to date".
///
/// <para>The case worth its own wording is GitHub's rate limit. Checks are
/// anonymous, and GitHub allows 60 anonymous API requests an hour per public
/// IP address — shared by every program (and every person) behind that
/// address. When it runs out the API answers 403 "rate limit exceeded", which
/// reads like a broken feed unless it is explained.</para>
/// </summary>
public static class UpdateCheckFailure
{
    /// <summary>Shown when GitHub refused the check for rate-limit reasons.</summary>
    public const string RateLimitedMessage =
        "GitHub is limiting update checks from this network right now " +
        "(60 an hour, shared by everything on the same internet connection). " +
        "Nothing is wrong with the install. Try again in up to an hour.";

    /// <summary>True when <paramref name="ex"/> is GitHub's rate limit
    /// (403 "rate limit exceeded", or 429) rather than a real outage.</summary>
    public static bool IsRateLimited(Exception ex)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is HttpRequestException { StatusCode: HttpStatusCode.TooManyRequests })
                return true;
            if (e.Message.Contains("rate limit", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>The user-facing sentence for a failed check.</summary>
    public static string Describe(Exception ex) =>
        IsRateLimited(ex) ? RateLimitedMessage : $"Could not reach the update server ({ex.Message})";

    /// <summary>A failed-check result carrying <see cref="Describe"/>'s text.</summary>
    public static UpdateCheckResult ToResult(Exception ex) =>
        new(UpdateAvailable: false, LatestVersion: Describe(ex), Notes: null, Failed: true);
}
