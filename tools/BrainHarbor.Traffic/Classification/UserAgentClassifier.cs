using System.Text.RegularExpressions;

namespace BrainHarbor.Traffic.Classification;

/// <summary>What a user agent string says about who sent it.</summary>
public readonly record struct UserAgentVerdict(TrafficClass Class, string Family);

/// <summary>
/// Classifies a request by user agent. First matching rule wins, so specific
/// rules sit above general ones (an AI crawler's UA often also says "bot").
/// A user agent is a claim, not proof — a scanner can call itself Chrome —
/// which is why the dashboard treats JavaScript page views, not "Browsers",
/// as the count of people.
/// </summary>
public static class UserAgentClassifier
{
    private sealed record Rule(Regex Pattern, TrafficClass Class, string Family);

    private static Rule R(string pattern, TrafficClass c, string family) =>
        new(new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled), c, family);

    private static readonly Rule[] Rules =
    [
        // AI crawlers and AI agents fetching on a user's behalf.
        R(@"GPTBot|OAI-SearchBot|ChatGPT-User", TrafficClass.AiCrawler, "OpenAI"),
        R(@"ClaudeBot|Claude-User|Claude-SearchBot|anthropic-ai", TrafficClass.AiCrawler, "Anthropic"),
        R(@"PerplexityBot|Perplexity-User", TrafficClass.AiCrawler, "Perplexity"),
        R(@"CCBot", TrafficClass.AiCrawler, "Common Crawl"),
        R(@"Bytespider", TrafficClass.AiCrawler, "ByteDance"),
        R(@"Amazonbot", TrafficClass.AiCrawler, "Amazon"),
        R(@"meta-externalagent|meta-externalfetcher|FacebookBot", TrafficClass.AiCrawler, "Meta AI"),
        R(@"Google-Extended|GoogleOther|Google-CloudVertexBot", TrafficClass.AiCrawler, "Google AI"),
        R(@"Applebot-Extended", TrafficClass.AiCrawler, "Apple AI"),
        R(@"cohere-ai|Diffbot|YouBot|AI2Bot|Timpibot|ImagesiftBot|omgili", TrafficClass.AiCrawler, "Other AI"),

        // Search engines.
        R(@"Googlebot|Google-InspectionTool|Storebot-Google|AdsBot-Google|Mediapartners-Google", TrafficClass.SearchEngine, "Google"),
        R(@"bingbot|BingPreview|msnbot|adidxbot", TrafficClass.SearchEngine, "Bing"),
        R(@"DuckDuckBot|DuckAssistBot", TrafficClass.SearchEngine, "DuckDuckGo"),
        R(@"YandexBot|YandexImages|YandexMobileBot", TrafficClass.SearchEngine, "Yandex"),
        R(@"Baiduspider", TrafficClass.SearchEngine, "Baidu"),
        R(@"Applebot", TrafficClass.SearchEngine, "Apple"),
        R(@"Slurp", TrafficClass.SearchEngine, "Yahoo"),
        R(@"SeznamBot|Qwantify|Qwantbot|PetalBot|Sogou web spider|Yeti/|MojeekBot", TrafficClass.SearchEngine, "Other search"),

        // Monitors, health checks, our own deploy smoke check.
        R(@"AlwaysOn", TrafficClass.Monitor, "Azure Always On"),
        R(@"HealthCheck|ReadyForRequest|Azure-Traffic-Manager|AzureMonitor|Edge Health Probe", TrafficClass.Monitor, "Azure health"),
        R(@"UptimeRobot|Pingdom|StatusCake|Uptime-Kuma|BetterUptime|Better Stack|Site24x7|Freshping|HetrixTools|updown\.io|GoogleStackdriverMonitoring", TrafficClass.Monitor, "Uptime service"),
        R(@"BrainHarbor-Smoke|BrainHarbor/", TrafficClass.Monitor, "BrainHarbor"),

        // Vulnerability scanners that identify themselves.
        R(@"zgrab|masscan|Nmap|Nuclei|sqlmap|nikto|WPScan|Acunetix|Nessus|OpenVAS|Qualys|CensysInspect|Expanse|Palo Alto|internet-measurement|InternetMeasurement|l9explore|l9tcpid|LeakIX|ModatScanner|Odin|fasthttp|Keydrop|Hello World|xfa1|Mozlila", TrafficClass.Scanner, "Scanner (self-identified)"),

        // SEO crawlers, link previewers, archivers.
        R(@"AhrefsBot|SemrushBot|MJ12bot|DotBot|BLEXBot|DataForSeoBot|serpstatbot|SeekportBot|rogerbot|Screaming Frog|SiteAuditBot", TrafficClass.OtherBot, "SEO crawler"),
        R(@"facebookexternalhit|Twitterbot|LinkedInBot|Slackbot|Discordbot|TelegramBot|WhatsApp/|SkypeUriPreview|Embedly|redditbot|Pinterestbot|Pinterest/0\.|vkShare|Iframely", TrafficClass.OtherBot, "Link preview"),
        R(@"archive\.org_bot|ia_archiver|Wayback", TrafficClass.OtherBot, "Archiver"),
        R(@"Feedly|Feedbin|Inoreader|NewsBlur|Tiny Tiny RSS|FreshRSS|rss|feed", TrafficClass.OtherBot, "Feed reader"),
        R(@"HeadlessChrome|PhantomJS|Puppeteer|Playwright|Selenium|Lighthouse|Chrome-Lighthouse|PageSpeed", TrafficClass.OtherBot, "Headless browser"),

        // Libraries and command-line tools.
        R(@"^curl/|^Wget|python-requests|python-urllib|Python/|aiohttp|httpx|Go-http-client|okhttp|Java/|Apache-HttpClient|libwww-perl|axios|node-fetch|undici|got \(|Ruby|PHP/|Dart/|reqwest|Scrapy|colly|winhttp|PowerShell|HTTPie|Postman", TrafficClass.OtherBot, "Script / library"),

        // Generic catch-alls — keep last among bot rules.
        // "bot" only as a whole word or right before / ; ) — so a CUBOT phone
        // is not a bot. No "monitor"/"preview"/"scan": real browsers' UAs can
        // carry those words (app names, device models).
        R(@"\bbot\b|bot/|bot;|bot\)|crawler|spider|scraper|fetcher|checker", TrafficClass.OtherBot, "Other bot"),

        // Something that looks like a browser.
        R(@"Mozilla/5\.0 .*(Chrome|Firefox|Safari|Edg|OPR|SamsungBrowser)", TrafficClass.Browser, "Browser"),
    ];

    public static UserAgentVerdict Classify(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return new(TrafficClass.OtherBot, "No user agent");
        }

        foreach (var rule in Rules)
        {
            if (rule.Pattern.IsMatch(userAgent))
            {
                return new(rule.Class, rule.Family);
            }
        }

        // Not a recognisable browser and not a known bot: a script or an
        // oddball. Counting it as a person would inflate the numbers.
        return new(TrafficClass.OtherBot, "Unrecognised");
    }

    /// <summary>Browser name for display, best effort.</summary>
    public static string BrowserName(string userAgent) =>
        userAgent.Contains("Edg/", StringComparison.Ordinal) ? "Edge"
        : userAgent.Contains("OPR/", StringComparison.Ordinal) ? "Opera"
        : userAgent.Contains("SamsungBrowser", StringComparison.Ordinal) ? "Samsung Internet"
        : userAgent.Contains("Firefox/", StringComparison.Ordinal) ? "Firefox"
        : userAgent.Contains("Chrome/", StringComparison.Ordinal) ? "Chrome"
        : userAgent.Contains("Safari/", StringComparison.Ordinal) ? "Safari"
        : "Other";
}
