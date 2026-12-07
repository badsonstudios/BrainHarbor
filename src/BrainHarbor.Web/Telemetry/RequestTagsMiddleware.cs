using System.Diagnostics;

namespace BrainHarbor.Web.Telemetry;

/// <summary>
/// Adds two facts to each request's telemetry so the local traffic dashboard
/// (WI-587) can tell readers from bots and scanners (WI-586):
///
/// - <see cref="UserAgentTag"/>: the browser's user agent. /privacy already says
///   we note "what kind of browser you use". Capped at
///   <see cref="MaxUserAgentLength"/> characters.
/// - <see cref="PathTag"/>: the path as the client ASKED for it. A 404 is
///   re-executed into /status/404, which overwrites the route and URL the
///   exporter records, so without this every scanner probe looks identical.
///   Path only: <see cref="HttpRequest.Path"/> never includes the query, so the
///   /trials ZIP cannot ride along.
///
/// Placed before the status-code re-execute so it sees the original request.
/// A no-op when nothing is listening (no connection string → no Activity).
/// </summary>
public sealed class RequestTagsMiddleware(RequestDelegate next)
{
    public const string UserAgentTag = "bh.user_agent";
    public const string PathTag = "bh.path";
    public const int MaxUserAgentLength = 400;

    public Task InvokeAsync(HttpContext context)
    {
        if (Activity.Current is { } activity)
        {
            var userAgent = context.Request.Headers.UserAgent.ToString();
            activity.SetTag(UserAgentTag,
                userAgent.Length > MaxUserAgentLength ? userAgent[..MaxUserAgentLength] : userAgent);
            activity.SetTag(PathTag, context.Request.Path.Value ?? "");
        }

        return next(context);
    }
}
