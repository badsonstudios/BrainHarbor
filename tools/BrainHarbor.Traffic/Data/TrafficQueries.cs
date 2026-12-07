using BrainHarbor.Traffic.Classification;

namespace BrainHarbor.Traffic.Data;

/// <summary>
/// The KQL the dashboard runs. Everything is aggregated in Log Analytics so a
/// 90-day load is a few thousand rows, not every request.
/// </summary>
public static class TrafficQueries
{
    public const int Days = 90;

    /// <summary>Requests with their user agent and the path as asked (WI-586 tags).</summary>
    private static string RequestBase => $$"""
        let probe = @"{{RequestPaths.ProbePattern}}";
        let asset = @"{{RequestPaths.AssetPattern}}";
        let reqs = AppRequests
            | where TimeGenerated > ago({{Days}}d)
            | extend tagged = bag_has_key(Properties, "bh.user_agent")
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

    public static string ProbedPaths => RequestBase + """
        reqs
        | where pathKind == "probe"
        | summarize d7 = countif(TimeGenerated > ago(7d)), d30 = countif(TimeGenerated > ago(30d)), d90 = count() by p
        | top 40 by d90 desc
        """;

    /// <summary>
    /// Some crawlers run JavaScript and so send page views too (bingbot,
    /// Applebot, HeadlessChrome all showed up on day one). Those that name
    /// themselves are dropped from every "reader" figure.
    /// </summary>
    private const string NotABot = """| where not(ClientBrowser has_any ("bot", "Headless", "crawler", "spider", "Applebot", "Lighthouse", "PhantomJS"))""";

    public static string ReaderDays => $$"""
        AppPageViews
        | where TimeGenerated > ago({{Days}}d)
        {{NotABot}}
        | summarize pageViews = count(), visitors = dcount(UserId) by day = startofday(TimeGenerated)
        """;

    /// <summary>Unique visitors cannot be summed from daily counts, so each range is counted directly.</summary>
    public static string ReaderTotals => $$"""
        AppPageViews
        | where TimeGenerated > ago({{Days}}d)
        {{NotABot}}
        | summarize d7 = countif(TimeGenerated > ago(7d)), d30 = countif(TimeGenerated > ago(30d)), d90 = count(),
                    v7 = dcountif(UserId, TimeGenerated > ago(7d)), v30 = dcountif(UserId, TimeGenerated > ago(30d)), v90 = dcount(UserId)
        | extend key = "all"
        """;

    private static string ReadersBy(string keyExpression, int top) => $$"""
        AppPageViews
        | where TimeGenerated > ago({{Days}}d)
        {{NotABot}}
        | extend key = {{keyExpression}}
        | summarize d7 = countif(TimeGenerated > ago(7d)), d30 = countif(TimeGenerated > ago(30d)), d90 = count(),
                    v7 = dcountif(UserId, TimeGenerated > ago(7d)), v30 = dcountif(UserId, TimeGenerated > ago(30d)), v90 = dcount(UserId)
            by key
        | top {{top}} by d90 desc
        """;

    public static string TopPages => ReadersBy("Name", 40);

    public static string Places => ReadersBy(
        """iff(isempty(ClientCity), ClientCountryOrRegion, strcat(ClientCity, ", ", ClientStateOrProvince, ", ", ClientCountryOrRegion))""", 30);

    public static string Browsers => ReadersBy("""strcat(ClientBrowser, " · ", ClientOS)""", 20);
}
