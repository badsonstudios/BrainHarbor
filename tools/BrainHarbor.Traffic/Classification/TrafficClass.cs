namespace BrainHarbor.Traffic.Classification;

/// <summary>
/// Who sent a server request. Declaration order is display order AND colour
/// order (see app.css --series-N): it was chosen so adjacent stacks stay
/// colour-blind distinguishable, so do not reorder casually.
/// </summary>
public enum TrafficClass
{
    /// <summary>A real browser user agent. Probably a person — the verified count is the page views.</summary>
    Browser,
    SearchEngine,
    AiCrawler,
    Monitor,
    OtherBot,
    Scanner,
    /// <summary>Recorded before WI-586 added the user agent to request telemetry.</summary>
    Unknown,
}

public static class TrafficClassInfo
{
    public static string Label(TrafficClass c) => c switch
    {
        TrafficClass.Browser => "Browsers",
        TrafficClass.SearchEngine => "Search engines",
        TrafficClass.AiCrawler => "AI crawlers",
        TrafficClass.Monitor => "Monitors & health checks",
        TrafficClass.OtherBot => "Other bots & scripts",
        TrafficClass.Scanner => "Vulnerability scanners",
        TrafficClass.Unknown => "Unknown (before tracking)",
        _ => c.ToString(),
    };

    public static string Description(TrafficClass c) => c switch
    {
        TrafficClass.Browser => "Looks like a normal web browser. Most are people; some bots disguise themselves.",
        TrafficClass.SearchEngine => "Google, Bing, DuckDuckGo and friends indexing the site. Good traffic.",
        TrafficClass.AiCrawler => "AI companies collecting pages (GPTBot, ClaudeBot, Perplexity, ...).",
        TrafficClass.Monitor => "Uptime checks, Azure health pings, the deploy smoke check.",
        TrafficClass.OtherBot => "Scripts and tools: curl, Python, SEO crawlers, link previewers, empty user agents.",
        TrafficClass.Scanner => "Probing for WordPress, PHP, .env files and other things this site doesn't have.",
        TrafficClass.Unknown => "Requests recorded before the site started noting the user agent (WI-586).",
        _ => "",
    };

    /// <summary>1-based categorical slot (CSS --series-N).</summary>
    public static int Slot(TrafficClass c) => (int)c + 1;

    public static IReadOnlyList<TrafficClass> All { get; } = Enum.GetValues<TrafficClass>();
}
