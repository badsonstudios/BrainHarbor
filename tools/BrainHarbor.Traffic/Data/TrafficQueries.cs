using BrainHarbor.Traffic.Classification;

namespace BrainHarbor.Traffic.Data;

/// <summary>
/// The KQL the dashboard runs. Everything is aggregated in Log Analytics so a
/// 90-day load is a few thousand rows, not every request.
/// </summary>
public static class TrafficQueries
{
    public const int Days = 90;

    /// <summary>
    /// Ranges are whole UTC days ending today, matching the charts: "last 7
    /// days" = today and the 6 days before it, not the last 168 hours.
    /// </summary>
    private static string Since(int days) => $"startofday(now()) - {days - 1}d";

    /// <summary>Requests with their user agent and the path as asked (WI-586 tags).</summary>
    private static string RequestBase => $$"""
        let probe = @"{{RequestPaths.ProbePattern}}";
        let asset = @"{{RequestPaths.AssetPattern}}";
        let reqs = AppRequests
            | where TimeGenerated >= {{Since(Days)}}
            | extend tagged = bag_has_key(Properties, "bh.path")   // always set by WI-586; an EMPTY user agent may be dropped by the exporter
            | extend ua = tostring(Properties["bh.user_agent"]), p = tostring(Properties["bh.path"])
            | extend p = iff(isempty(p), tostring(parse_url(Url).Path), p)
            | extend pathKind = case(p matches regex probe, "probe",
                                 p startswith "/api/", "api",
                                 p matches regex asset, "asset",
                                 "page");
        """;

    public static string Requests => RequestBase + """
        reqs
        | summarize n = count(), errors = countif(toint(ResultCode) >= 500)
            by day = startofday(TimeGenerated), ua, tagged, pathKind
        """;

    public static string ProbedPaths => RequestBase + $$"""
        reqs
        | where pathKind == "probe"
        | summarize d7 = countif(TimeGenerated >= {{Since(7)}}), d30 = countif(TimeGenerated >= {{Since(30)}}), d90 = count() by p
        """;

    /// <summary>
    /// Some crawlers run JavaScript and so send page views too (bingbot,
    /// Applebot, HeadlessChrome all showed up on day one). Those that name
    /// themselves are dropped from every "reader" figure. A SUBSTRING match:
    /// `has_any` matches whole terms only and let "bingbot 2.0" and
    /// "HeadlessChrome 149.0" through on day one.
    /// </summary>
    private const string NotABot = """| where not(ClientBrowser matches regex @"(?i)bot|headless|crawler|spider|lighthouse|phantomjs")""";

    public static string ReaderDays => $$"""
        AppPageViews
        | where TimeGenerated >= {{Since(Days)}}
        {{NotABot}}
        | summarize pageViews = count(), visitors = dcount(UserId) by day = startofday(TimeGenerated)
        """;

    /// <summary>Unique visitors cannot be summed from daily counts, so each range is counted directly.</summary>
    public static string ReaderTotals => $$"""
        AppPageViews
        | where TimeGenerated >= {{Since(Days)}}
        {{NotABot}}
        | summarize d7 = countif(TimeGenerated >= {{Since(7)}}), d30 = countif(TimeGenerated >= {{Since(30)}}), d90 = count(),
                    v7 = dcountif(UserId, TimeGenerated >= {{Since(7)}}), v30 = dcountif(UserId, TimeGenerated >= {{Since(30)}}), v90 = dcount(UserId)
        | extend key = "all"
        """;

    private static string ReadersBy(string keyExpression, int top) => $$"""
        AppPageViews
        | where TimeGenerated >= {{Since(Days)}}
        {{NotABot}}
        | extend key = {{keyExpression}}
        | summarize d7 = countif(TimeGenerated >= {{Since(7)}}), d30 = countif(TimeGenerated >= {{Since(30)}}), d90 = count(),
                    v7 = dcountif(UserId, TimeGenerated >= {{Since(7)}}), v30 = dcountif(UserId, TimeGenerated >= {{Since(30)}}), v90 = dcount(UserId)
            by key
        | top {{top}} by d90 desc   // generous: the page picks the top N for the chosen range
        """;

    public static string TopPages => ReadersBy("Name", 2000);

    public static string Places => ReadersBy(
        """strcat(iff(isempty(ClientCity), "", strcat(ClientCity, ", ")), iff(isempty(ClientStateOrProvince), "", strcat(ClientStateOrProvince, ", ")), ClientCountryOrRegion)""", 2000);

    public static string Browsers => ReadersBy("""strcat(ClientBrowser, " · ", ClientOS)""", 2000);
}
