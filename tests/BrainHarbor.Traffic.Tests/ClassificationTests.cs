using System.Text.RegularExpressions;
using BrainHarbor.Traffic.Classification;
using BrainHarbor.Traffic.Data;

namespace BrainHarbor.Traffic.Tests;

/// <summary>
/// WI-587: the rules that decide who a request came from. The user agents
/// below are real strings of the kind each sender uses.
/// </summary>
public class ClassificationTests
{
    [Theory]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/145.0.0.0 Safari/537.36", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_7 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/27.2 Mobile/15E148 Safari/604.1", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 14.5; rv:135.0) Gecko/20100101 Firefox/135.0", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (compatible; Googlebot/2.1; +http://www.google.com/bot.html)", TrafficClass.SearchEngine)]
    [InlineData("Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; Googlebot/2.1; +http://www.google.com/bot.html) Chrome/145.0.0.0 Safari/537.36", TrafficClass.SearchEngine)]
    [InlineData("Mozilla/5.0 (compatible; bingbot/2.0; +http://www.bing.com/bingbot.htm)", TrafficClass.SearchEngine)]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/17.4 Safari/605.1.15 (Applebot/0.1; +http://www.apple.com/go/applebot)", TrafficClass.SearchEngine)]
    [InlineData("Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; GPTBot/1.2; +https://openai.com/gptbot)", TrafficClass.AiCrawler)]
    [InlineData("Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; ClaudeBot/1.0; +claudebot@anthropic.com)", TrafficClass.AiCrawler)]
    [InlineData("Mozilla/5.0 AppleWebKit/537.36 (KHTML, like Gecko; compatible; PerplexityBot/1.0; +https://perplexity.ai/perplexitybot)", TrafficClass.AiCrawler)]
    [InlineData("meta-externalagent/1.1 (+https://developers.facebook.com/docs/sharing/webmasters/crawler)", TrafficClass.AiCrawler)]
    [InlineData("CCBot/2.0 (https://commoncrawl.org/faq/)", TrafficClass.AiCrawler)]
    [InlineData("AlwaysOn", TrafficClass.Monitor)]
    [InlineData("ReadyForRequest/1.0 (HealthCheck)", TrafficClass.Monitor)]
    [InlineData("Mozilla/5.0+(compatible; UptimeRobot/2.0; http://www.uptimerobot.com/)", TrafficClass.Monitor)]
    [InlineData("Mozilla/5.0 zgrab/0.x", TrafficClass.Scanner)]
    [InlineData("Mozilla/5.0 (compatible; CensysInspect/1.1; +https://about.censys.io/)", TrafficClass.Scanner)]
    [InlineData("curl/8.5.0", TrafficClass.OtherBot)]
    [InlineData("python-requests/2.32.3", TrafficClass.OtherBot)]
    [InlineData("Go-http-client/1.1", TrafficClass.OtherBot)]
    [InlineData("Mozilla/5.0 (compatible; AhrefsBot/7.0; +http://ahrefs.com/robot/)", TrafficClass.OtherBot)]
    [InlineData("facebookexternalhit/1.1 (+http://www.facebook.com/externalhit_uatext.php)", TrafficClass.OtherBot)]
    [InlineData("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/149.0.0.0 Safari/537.36", TrafficClass.OtherBot)]
    // Real readers inside apps and on unusual phones (/review round 1).
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/22B83 [FBAN/FBIOS;FBAV/490.0.0.44.107;FBBV/662466390;FBDV/iPhone15,3;FBMD/iPhone;FBSN/iOS;FBSV/18.1;FBSS/3;FBCR/;FBID/phone;FBLC/en_US;FBOP/80] Safari/604.1", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (Linux; Android 14; Pixel 8 Build/AP2A.240805.005; wv) AppleWebKit/537.36 (KHTML, like Gecko) Version/4.0 Chrome/131.0.6778.39 Mobile Safari/537.36 Instagram 357.0.0.25.101 Android", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 17_5 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Mobile/15E148 Safari/604.1 [Pinterest/iOS]", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (Linux; Android 10; HD1913) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.6778.39 Mobile Safari/537.36 EdgA/131.0.2903.87", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (Linux; Android 9; CUBOT X20 PRO) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Mobile Safari/537.36", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (Linux; Android 13; SM-A536B) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Mobile Safari/537.36 (Ecosia android@131.0.6778.39)", TrafficClass.Browser)]
    [InlineData("Mozilla/5.0 (compatible; Pinterestbot/1.0; +http://www.pinterest.com/bot.html)", TrafficClass.OtherBot)]
    [InlineData("", TrafficClass.OtherBot)]
    [InlineData("SomethingWeird", TrafficClass.OtherBot)]
    public void UserAgentsLandInTheRightClass(string userAgent, TrafficClass expected) =>
        Assert.Equal(expected, UserAgentClassifier.Classify(userAgent).Class);

    [Theory]
    [InlineData("/wp-login.php")]
    [InlineData("/wp-admin/install.php")]
    [InlineData("/.env")]
    [InlineData("/api/.env")]
    [InlineData("/.git/config")]
    [InlineData("/xmlrpc.php")]
    [InlineData("/vendor/phpunit/phpunit/src/Util/PHP/eval-stdin.php")]
    [InlineData("/cgi-bin/luci")]
    [InlineData("/actuator/health")]
    [InlineData("/phpmyadmin/")]
    [InlineData("/admin.php")]
    [InlineData("/.env.swp")]
    [InlineData("/.env.backup")]
    [InlineData("/.git-credentials")]
    [InlineData("/index.php/admin")]
    [InlineData("/backup.sql")]
    public void ScannerPathsAreProbes(string path) =>
        Assert.Matches(new Regex(RequestPaths.ProbePattern), path);

    /// <summary>
    /// BrainHarbor's own paths must never count as probes. Day one of real
    /// data caught the App Insights SDK under /js/vendor/ being counted.
    /// </summary>
    [Theory]
    [InlineData("/")]
    [InlineData("/research")]
    [InlineData("/research/a-newer-way-to-read-tumor-dna-may-help-doctors-identify-brain-tumors")]
    [InlineData("/trials")]
    [InlineData("/admin")]
    [InlineData("/admin/login")]
    [InlineData("/js/vendor/ai.3.4.6.gbl.min.tpcv1ix46z.js")]
    [InlineData("/js/vendor/ai.3.4.6.gbl.min.js.map")]
    [InlineData("/tumors/glioblastoma")]
    [InlineData("/treatments/palliative-care")]
    [InlineData("/get-help-now")]
    [InlineData("/status/404")]
    [InlineData("/feed.xml")]
    [InlineData("/css/site.gz4k1x.css")]      // fingerprinted asset whose hash starts like an extension
    [InlineData("/js/app.bak9z2.js")]
    [InlineData("/.well-known/security.txt")]
    public void OurOwnPathsAreNotProbes(string path) =>
        Assert.DoesNotMatch(new Regex(RequestPaths.ProbePattern), path);

    [Theory]
    [InlineData("/css/site.abc123.css", true)]
    [InlineData("/js/htmx.min.js", true)]
    [InlineData("/img/logo.png", true)]
    [InlineData("/robots.txt", true)]
    [InlineData("/sitemap.xml", true)]
    [InlineData("/research", false)]
    [InlineData("/tumors/glioblastoma", false)]
    public void AssetsAreSeparatedFromPages(string path, bool isAsset) =>
        Assert.Equal(isAsset, new Regex(RequestPaths.AssetPattern).IsMatch(path));

    [Fact]
    public void AProbePathIsAScannerWhateverTheUserAgentClaims()
    {
        var bucket = new RequestBucket(new DateOnly(2026, 12, 7),
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) Chrome/145.0.0.0 Safari/537.36", Tagged: true, "probe", 3, 0);

        Assert.Equal(TrafficClass.Scanner, bucket.Verdict.Class);
    }

    [Fact]
    public void ARequestFromBeforeTrackingIsUnknownNotABot()
    {
        var bucket = new RequestBucket(new DateOnly(2026, 12, 6), "", Tagged: false, "page", 10, 0);

        Assert.Equal(TrafficClass.Unknown, bucket.Verdict.Class);
    }

    /// <summary>
    /// The patterns are sent to Log Analytics, whose regex engine (RE2) has no
    /// lookarounds or backreferences. Keep them out so the KQL never fails.
    /// </summary>
    [Fact]
    public void PathPatternsAvoidSyntaxRe2CannotRun()
    {
        foreach (var pattern in new[] { RequestPaths.ProbePattern, RequestPaths.AssetPattern })
        {
            Assert.DoesNotContain("(?=", pattern);
            Assert.DoesNotContain("(?!", pattern);
            Assert.DoesNotContain("(?<", pattern);
            Assert.DoesNotMatch(@"\\[1-9]", pattern);
            Assert.DoesNotContain("\"", pattern);   // would end the KQL @"..." literal
        }
    }

    /// <summary>Colour slots are fixed per class: the palette's validated order.</summary>
    [Fact]
    public void EveryClassHasItsOwnSlotWithinTheValidatedSeven()
    {
        var slots = TrafficClassInfo.All.Select(TrafficClassInfo.Slot).ToList();

        Assert.Equal(slots.Count, slots.Distinct().Count());
        Assert.All(slots, s => Assert.InRange(s, 1, 7));
    }

    /// <summary>Five ticks, whole and distinct, at every scale the site will see.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    [InlineData(13)]
    [InlineData(39)]
    [InlineData(153)]
    [InlineData(20616)]
    public void AxisTicksAreWholeDistinctAndCoverTheData(double max)
    {
        var top = BrainHarbor.Traffic.Components.Charts.StackedBarChart.NiceMax(max);
        var ticks = Enumerable.Range(0, 5).Select(k => top * k / 4).ToList();

        Assert.True(top >= max);
        Assert.All(ticks, t => Assert.Equal(Math.Round(t), t));
        Assert.Equal(5, ticks.Select(BrainHarbor.Traffic.Components.Charts.StackedBarChart.Compact).Distinct().Count());
    }
}
