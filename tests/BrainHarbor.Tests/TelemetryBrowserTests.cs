using System.Collections.Concurrent;
using BrainHarbor.Web.Telemetry;
using Microsoft.Playwright;

namespace BrainHarbor.Tests;

/// <summary>
/// WI-584, in a real browser: what the Application Insights script actually
/// sends, and to whom. Each fact here is a sentence on /privacy.
///
/// The connection string points at a closed loopback port, and every request
/// leaving the page is intercepted — so the test sees the exact payload
/// Microsoft would receive, and nothing reaches the internet.
/// </summary>
[Trait("Category", "E2E")]
[Collection(DatabaseCollection.Name)]
public sealed class TelemetryBrowserTests : IClassFixture<TelemetryBrowserTests.ConfiguredSite>, IAsyncLifetime
{
    private const string Ingestion = "http://127.0.0.1:9/";

    /// <summary>One site for the whole class, with a connection string set.</summary>
    public sealed class ConfiguredSite : IDisposable
    {
        public KestrelWebApplicationFactory Factory { get; } = new()
        {
            Settings = new Dictionary<string, string>
            {
                [TelemetrySetup.ConnectionStringKey] =
                    $"InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint={Ingestion}",
                // Two hosts in one process — see TelemetrySetup.ServerSideKey.
                // The server half is covered by TelemetryHostTests.
                [TelemetrySetup.ServerSideKey] = "false",
            },
        };

        public void Dispose() => Factory.Dispose();
    }

    private readonly KestrelWebApplicationFactory _factory;

    public TelemetryBrowserTests(ConfiguredSite site) => _factory = site.Factory;

    private IPlaywright? _playwright;
    private IBrowser? _browser;

    public async Task InitializeAsync()
    {
        var exitCode = Microsoft.Playwright.Program.Main(["install", "chromium"]);
        if (exitCode != 0)
        {
            throw new InvalidOperationException($"Playwright browser install failed (exit {exitCode}).");
        }

        _playwright = await Playwright.CreateAsync();
        _browser = await _playwright.Chromium.LaunchAsync();
        _factory.EnsureServer();
    }

    public async Task DisposeAsync()
    {
        if (_browser is not null) await _browser.DisposeAsync();
        _playwright?.Dispose();
    }

    private sealed record Visit(
        string Payload,
        IReadOnlyList<string> OffSiteUrls,
        IReadOnlyList<BrowserContextCookiesResult> Cookies,
        IReadOnlyList<string> StorageKeys);

    private const string LocatedHome = "/?zip=10001&lat=40.7484&lon=-73.9857#near-me";

    /// <summary>
    /// Opens a page (by default one whose URL and referrer both carry a
    /// location), lets it finish loading, flushes the SDK until it goes quiet,
    /// and returns everything it sent plus every request that left the site.
    /// Waiting for quiet matters: PageviewPerformance is queued after `load`,
    /// so stopping at the first batch would never look at it.
    /// </summary>
    private async Task<Visit> VisitAsync(string? timeZone, string pathAndQuery = LocatedHome, bool throwAnError = false)
    {
        var context = await _browser!.NewContextAsync(new() { TimezoneId = timeZone });
        var sent = new ConcurrentQueue<string>();
        var offSite = new ConcurrentQueue<string>();
        var site = new Uri(_factory.ServerAddress);

        await context.RouteAsync("**/*", async route =>
        {
            var url = new Uri(route.Request.Url);
            if (url.Host == site.Host && url.Port == site.Port)
            {
                await route.ContinueAsync();
                return;
            }

            offSite.Enqueue(route.Request.Url);
            if (route.Request.Url.StartsWith(Ingestion, StringComparison.Ordinal))
            {
                sent.Enqueue(route.Request.PostData ?? "");
                await route.FulfillAsync(new() { Status = 200, Body = "{\"itemsReceived\":1,\"itemsAccepted\":1,\"errors\":[]}" });
                return;
            }

            await route.AbortAsync();
        });

        var page = await context.NewPageAsync();
        var errors = new ConcurrentQueue<string>();
        page.PageError += (_, error) => errors.Enqueue(error);
        page.Console += (_, message) =>
        {
            if (message.Type == "error") errors.Enqueue(message.Text);
        };
        await page.GotoAsync(
            _factory.ServerAddress.TrimEnd('/') + pathAndQuery,
            new() { Referer = "https://search.example/results?q=glioma+10001", WaitUntil = WaitUntilState.Load });
        try
        {
            await page.WaitForFunctionAsync("() => window.appInsights !== undefined", null, new() { Timeout = 10_000 });
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException(
                "telemetry.js never set window.appInsights. Page errors: " + string.Join(" | ", errors));
        }

        if (throwAnError)
        {
            // An uncaught error whose message names a located URL — what an
            // inline script failing on /trials?zip=… would look like.
            await page.EvaluateAsync("() => setTimeout(() => { throw new Error('boom at /trials?zip=10001&lat=40.7484'); })");
            await Task.Delay(300);
        }

        // Flush, wait for quiet, repeat once: catches items queued after load.
        for (var round = 0; round < 2; round++)
        {
            await page.EvaluateAsync("() => window.appInsights.flush()");
            await WaitForQuiet(sent, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(15));
        }

        var storageKeys = await page.EvaluateAsync<string[]>(
            "() => Object.keys(window.sessionStorage).concat(Object.keys(window.localStorage))");
        var cookies = await context.CookiesAsync();
        await context.DisposeAsync();
        return new Visit(string.Join("\n", sent), [.. offSite], cookies, storageKeys);
    }

    /// <summary>Returns once something has been sent and nothing new has arrived for <paramref name="quiet"/>.</summary>
    private static async Task WaitForQuiet(ConcurrentQueue<string> sent, TimeSpan quiet, TimeSpan max)
    {
        var deadline = DateTime.UtcNow + max;
        var lastCount = -1;
        var lastChange = DateTime.UtcNow;
        while (DateTime.UtcNow < deadline)
        {
            if (sent.Count != lastCount)
            {
                lastCount = sent.Count;
                lastChange = DateTime.UtcNow;
            }
            else if (lastCount > 0 && DateTime.UtcNow - lastChange >= quiet)
            {
                return;
            }

            await Task.Delay(100);
        }
    }

    private static void AssertNoLocation(string payload)
    {
        Assert.DoesNotContain("10001", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("40.7484", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("73.9857", payload, StringComparison.Ordinal);
        Assert.DoesNotContain("zip=", payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APageViewIsSentWithNoLocationInIt()
    {
        var visit = await VisitAsync(timeZone: "America/New_York");

        Assert.Contains("PageviewData", visit.Payload, StringComparison.Ordinal);
        Assert.Contains("PageviewPerformance", visit.Payload, StringComparison.Ordinal);
        AssertNoLocation(visit.Payload);
        Assert.DoesNotContain("near-me", visit.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("glioma", visit.Payload, StringComparison.Ordinal);
        // Not on /privacy's list, so not sent even with the query stripped.
        Assert.DoesNotContain("search.example", visit.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("refUri", visit.Payload, StringComparison.Ordinal);
    }

    /// <summary>
    /// /search titles the page "Search: &lt;query&gt;", and the SDK names a page
    /// view after document.title. The reader's words must not leave the page.
    /// </summary>
    [Fact]
    public async Task ASearchSendsThePathAndNotWhatTheReaderTyped()
    {
        var visit = await VisitAsync(timeZone: "America/New_York", pathAndQuery: "/search?q=glioblastoma+my+son+10001");

        Assert.Contains("PageviewData", visit.Payload, StringComparison.Ordinal);
        Assert.Contains("\"name\":\"/search\"", visit.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("glioblastoma", visit.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("my son", visit.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Search:", visit.Payload, StringComparison.Ordinal);
        AssertNoLocation(visit.Payload);
    }

    /// <summary>Traffic only: a browser error is not reported, so its message cannot leak.</summary>
    [Fact]
    public async Task ABrowserErrorIsNotSent()
    {
        var visit = await VisitAsync(timeZone: "America/New_York", throwAnError: true);

        Assert.Contains("PageviewData", visit.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("ExceptionData", visit.Payload, StringComparison.Ordinal);
        Assert.DoesNotContain("boom", visit.Payload, StringComparison.Ordinal);
        AssertNoLocation(visit.Payload);
    }

    /// <summary>"Only our own resource": no CDN config fetch, no other host.</summary>
    [Fact]
    public async Task NothingLeavesThePageExceptTelemetryToOurOwnResource()
    {
        var visit = await VisitAsync(timeZone: "America/New_York");

        Assert.NotEmpty(visit.OffSiteUrls);
        Assert.All(visit.OffSiteUrls, url => Assert.StartsWith(Ingestion, url, StringComparison.Ordinal));
    }

    /// <summary>/privacy names two cookies and nothing else stored in the browser.</summary>
    [Fact]
    public async Task OutsideEuropeTheVisitorCookiesAreSetAndNothingIsStored()
    {
        var visit = await VisitAsync(timeZone: "America/Chicago");

        Assert.Contains(visit.Cookies, c => c.Name == "ai_user");
        Assert.DoesNotContain(visit.StorageKeys, k => k.StartsWith("AI", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// /privacy: "If your device is set to a time zone in Europe, we do not set
    /// them." Includes EU/EEA zones outside Europe/* and UTC, which says nothing
    /// about where the reader is.
    /// </summary>
    [Theory]
    [InlineData("Europe/Berlin")]
    [InlineData("Atlantic/Canary")]
    [InlineData("Atlantic/Reykjavik")]
    [InlineData("UTC")]
    public async Task InAEuropeanOrUnknownTimeZoneNoCookieIsSetButTheVisitStillCounts(string timeZone)
    {
        var visit = await VisitAsync(timeZone);

        Assert.DoesNotContain(visit.Cookies, c => c.Name.StartsWith("ai_", StringComparison.Ordinal));
        Assert.DoesNotContain(visit.StorageKeys, k => k.StartsWith("AI", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("PageviewData", visit.Payload, StringComparison.Ordinal);
    }
}
