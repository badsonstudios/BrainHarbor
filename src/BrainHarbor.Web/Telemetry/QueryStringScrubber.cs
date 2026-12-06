using System.Diagnostics;
using OpenTelemetry;

namespace BrainHarbor.Web.Telemetry;

/// <summary>
/// Drops the query string from every span before it is exported to
/// Application Insights (WI-584).
///
/// **Privacy, not tidiness.** Two URLs on this site carry a reader's location:
/// <c>/trials?zip=…&amp;lat=…&amp;lon=…</c> (the browser's own request) and the
/// outgoing ClinicalTrials.gov call, whose URL holds
/// <c>filter.geo=distance(&lt;lat&gt;,&lt;lon&gt;,50mi)</c>. /privacy promises the ZIP is
/// never written to our logs and never sent to Microsoft. OpenTelemetry's own
/// instrumentation already redacts query VALUES by default; this removes the
/// query entirely, so the promise does not rest on a library default that a
/// version bump or an environment variable could switch off.
///
/// Registered BEFORE <c>UseAzureMonitor</c> so it runs ahead of the exporter's
/// processor in the pipeline.
/// </summary>
public sealed class QueryStringScrubber : BaseProcessor<Activity>
{
    /// <summary>Tags that hold a whole URL or a path-plus-query.</summary>
    internal static readonly string[] UrlTags = ["url.full", "http.url", "http.target"];

    /// <summary>Tags that hold ONLY the query string.</summary>
    internal static readonly string[] QueryTags = ["url.query"];

    public override void OnEnd(Activity data) => Scrub(data);

    internal static void Scrub(Activity activity)
    {
        foreach (var tag in QueryTags)
        {
            if (activity.GetTagItem(tag) is not null)
            {
                activity.SetTag(tag, null);
            }
        }

        foreach (var tag in UrlTags)
        {
            if (activity.GetTagItem(tag) is string url)
            {
                activity.SetTag(tag, WithoutQuery(url));
            }
        }
    }

    /// <summary>Everything before the first <c>?</c> (and any <c>#</c>).</summary>
    internal static string WithoutQuery(string url)
    {
        var cut = url.IndexOfAny(['?', '#']);
        return cut < 0 ? url : url[..cut];
    }
}
