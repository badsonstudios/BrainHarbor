using System.Diagnostics;
using System.Reflection;
using BrainHarbor.Web.Telemetry;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace BrainHarbor.Tests;

/// <summary>
/// WI-584: Application Insights, and the two /privacy promises that ride on
/// it — the /trials ZIP never reaches Microsoft, and nothing is sent unless
/// production configures it.
/// </summary>
public class TelemetryTests
{
    /// <summary>Points at a closed loopback port: nothing can actually be sent.</summary>
    internal const string FakeConnectionString =
        "InstrumentationKey=00000000-0000-0000-0000-000000000000;IngestionEndpoint=http://127.0.0.1:9/";

    [Theory]
    [InlineData("https://brainharbor.org/trials?zip=10001&lat=40.75&lon=-73.99", "https://brainharbor.org/trials")]
    [InlineData("/trials?zip=10001", "/trials")]
    [InlineData("https://clinicaltrials.gov/api/v2/studies?filter.geo=distance(40.75,-73.99,50mi)", "https://clinicaltrials.gov/api/v2/studies")]
    [InlineData("https://brainharbor.org/glossary#ependymoma", "https://brainharbor.org/glossary")]
    [InlineData("https://brainharbor.org/research", "https://brainharbor.org/research")]
    public void WithoutQueryKeepsOnlyThePath(string url, string expected) =>
        Assert.Equal(expected, QueryStringScrubber.WithoutQuery(url));

    [Fact]
    public void ScrubRemovesTheQueryFromEveryUrlBearingTag()
    {
        using var activity = new Activity("test");
        activity.SetTag("url.query", "?zip=10001&lat=40.75");
        activity.SetTag("url.full", "https://clinicaltrials.gov/api/v2/studies?filter.geo=distance(40.75,-73.99,50mi)");
        activity.SetTag("http.url", "https://brainharbor.org/trials?zip=10001");
        activity.SetTag("http.target", "/trials?zip=10001");
        activity.SetTag("url.path", "/trials");

        QueryStringScrubber.Scrub(activity);

        Assert.Null(activity.GetTagItem("url.query"));
        Assert.Equal("https://clinicaltrials.gov/api/v2/studies", activity.GetTagItem("url.full"));
        Assert.Equal("https://brainharbor.org/trials", activity.GetTagItem("http.url"));
        Assert.Equal("/trials", activity.GetTagItem("http.target"));
        Assert.Equal("/trials", activity.GetTagItem("url.path"));

        var everything = string.Join(" ", activity.TagObjects.Select(t => t.Value?.ToString()));
        Assert.DoesNotContain("10001", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("40.75", everything, StringComparison.Ordinal);
    }

    /// <summary>
    /// ILogger output is exported to Application Insights, against a 0.15 GB/day
    /// cap. On day one Npgsql's per-command Information logs were 60% of
    /// ingestion and on course to hit the cap every afternoon (WI-585), and
    /// HttpClient's Information logs carry the ClinicalTrials.gov URL (WI-584).
    /// </summary>
    [Theory]
    [InlineData("Npgsql")]
    [InlineData("System.Net.Http.HttpClient")]
    [InlineData("Microsoft.AspNetCore")]
    public void NoisyOrUrlBearingLoggersStayAtWarning(string category)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var level = json.RootElement.GetProperty("Logging").GetProperty("LogLevel").GetProperty(category).GetString();
        Assert.Equal("Warning", level);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/trials", true)]
    [InlineData("/privacy", true)]
    [InlineData("/admin", false)]
    [InlineData("/admin/login", false)]
    [InlineData("/Admin/Queue", false)]
    [InlineData("/dev/anything", false)]
    [InlineData("/administrator-guide", true)]
    public void TheBrowserScriptSkipsDanOwnPages(string path, bool tracked) =>
        Assert.Equal(tracked, TelemetrySetup.TracksInBrowser(path));
}

/// <summary>
/// WI-584. The parts that need the real app: the layout's script tags and the
/// server-side processor order.
/// </summary>
[Trait("Category", "Database")]
[Collection(DatabaseCollection.Name)]
public class TelemetryHostTests : IClassFixture<TelemetryHostTests.Sites>
{
    /// <summary>
    /// ONE configured host for the whole class. Two live hosts with Azure
    /// Monitor on would both sample the same request Activity and the second
    /// throws (see TelemetrySetup.ServerSideKey) — a per-test factory made
    /// these tests pass or fail by run order.
    /// </summary>
    public sealed class Sites : IDisposable
    {
        public WebApplicationFactory<Program> Plain { get; } = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
                builder.UseSetting("ConnectionStrings:BrainHarbor", TestDatabase.ConnectionString));

        public WebApplicationFactory<Program> Configured { get; } = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseSetting("ConnectionStrings:BrainHarbor", TestDatabase.ConnectionString);
                builder.UseSetting(TelemetrySetup.ConnectionStringKey, TelemetryTests.FakeConnectionString);
            });

        public void Dispose()
        {
            Plain.Dispose();
            Configured.Dispose();
        }
    }

    private readonly WebApplicationFactory<Program> _plain;
    private readonly WebApplicationFactory<Program> _configured;

    public TelemetryHostTests(Sites sites)
    {
        _plain = sites.Plain;
        _configured = sites.Configured;
    }

    /// <summary>Dev and every test run must send nothing anywhere.</summary>
    [Fact]
    public async Task WithoutAConnectionStringNoPageLoadsTheScript()
    {
        var html = await _plain.CreateClient().GetStringAsync("/");

        Assert.DoesNotContain("telemetry.js", html, StringComparison.Ordinal);
        Assert.DoesNotContain("ai.3.", html, StringComparison.Ordinal);
        Assert.Null(_plain.Services.GetService<TracerProvider>());
    }

    [Fact]
    public async Task WithAConnectionStringReaderPagesLoadTheScriptDeferred()
    {
        var html = await _configured.CreateClient().GetStringAsync("/");

        // MapStaticAssets fingerprints file names (telemetry.<hash>.js).
        Assert.Matches(@"<script src=""/js/vendor/ai\.3\.4\.6\.gbl\.min(\.[a-z0-9]+)?\.js"" defer>", html);
        Assert.Matches(@"<script src=""/js/telemetry(\.[a-z0-9]+)?\.js"" defer data-connection-string=""InstrumentationKey=", html);
        // The SDK must load before the script that uses it (both deferred, so document order).
        Assert.True(html.IndexOf("/js/vendor/ai.3.", StringComparison.Ordinal)
            < html.IndexOf("/js/telemetry", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheAdminLoginPageNeverLoadsTheScript()
    {
        var html = await _configured.CreateClient().GetStringAsync("/admin/login");

        Assert.DoesNotContain("telemetry.js", html, StringComparison.Ordinal);
    }

    /// <summary>
    /// WI-586. The dashboard tells readers from bots and scanners by user agent
    /// and by the path a client asked for. A 404 is re-executed into
    /// /status/404, so the original path has to be captured before that, and
    /// it must be the PATH only — never the query.
    /// </summary>
    [Fact]
    public async Task RequestTelemetryCarriesTheUserAgentAndThePathAsAsked()
    {
        var stopped = new System.Collections.Concurrent.ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);

        var client = _configured.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (compatible; Googlebot/2.1)");
        var response = await client.GetAsync("/wp-login.php?zip=10001");
        Assert.Equal(System.Net.HttpStatusCode.NotFound, response.StatusCode);

        var request = await StoppedAsync(stopped, a => (a.GetTagItem(RequestTagsMiddleware.PathTag) as string) == "/wp-login.php");
        Assert.Equal("Mozilla/5.0 (compatible; Googlebot/2.1)", request.GetTagItem(RequestTagsMiddleware.UserAgentTag));
        Assert.DoesNotContain(stopped, a => (a.GetTagItem(RequestTagsMiddleware.PathTag) as string)?.Contains("10001") == true);
    }

    /// <summary>
    /// The request Activity stops a moment AFTER the in-memory client has its
    /// response, so wait for it rather than racing it.
    /// </summary>
    private static async Task<Activity> StoppedAsync(
        System.Collections.Concurrent.ConcurrentQueue<Activity> stopped, Func<Activity, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            var found = stopped.Where(match).ToList();
            if (found.Count > 0)
            {
                return Assert.Single(found);
            }

            await Task.Delay(25);
        }

        throw new Xunit.Sdk.XunitException("The request Activity never stopped with the expected tags.");
    }

    [Fact]
    public async Task AnOverlongUserAgentIsCapped()
    {
        var stopped = new System.Collections.Concurrent.ConcurrentQueue<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "Microsoft.AspNetCore",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Enqueue,
        };
        ActivitySource.AddActivityListener(listener);

        var client = _configured.CreateClient();
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "probe/" + new string('x', 2000));
        await client.GetAsync("/get-help-now");

        var request = await StoppedAsync(stopped, a => (a.GetTagItem(RequestTagsMiddleware.PathTag) as string) == "/get-help-now"
            && (a.GetTagItem(RequestTagsMiddleware.UserAgentTag) as string)?.StartsWith("probe/") == true);
        Assert.Equal(RequestTagsMiddleware.MaxUserAgentLength, ((string)request.GetTagItem(RequestTagsMiddleware.UserAgentTag)!).Length);
    }

    /// <summary>
    /// The scrubber only protects the ZIP if it sees each span BEFORE the Azure
    /// exporter does. Processors run in registration order, so this reads the
    /// built pipeline and checks the order rather than trusting the comment in
    /// TelemetrySetup. It reflects over OpenTelemetry internals on purpose: if
    /// an upgrade changes them, this should fail loudly and be re-checked, not
    /// pass by default.
    /// </summary>
    [Fact]
    public void TheScrubberRunsBeforeTheExporter()
    {
        var provider = _configured.Services.GetRequiredService<TracerProvider>();
        var chain = ProcessorChain(provider);
        var processors = chain.Select(p => p.GetType()).ToList();

        var scrubber = processors.FindIndex(t => t == typeof(QueryStringScrubber));
        // The Azure Monitor exporter specifically — not any *Export* processor.
        var exporter = chain.FindIndex(WrapsAzureMonitorExporter);

        Assert.True(scrubber >= 0, $"No scrubber in: {string.Join(", ", processors.Select(t => t.Name))}");
        Assert.True(exporter >= 0, $"No exporting processor in: {string.Join(", ", processors.Select(t => t.Name))}");
        Assert.True(scrubber < exporter,
            $"Scrubber at {scrubber}, exporter at {exporter}: {string.Join(", ", processors.Select(t => t.Name))}");
    }

    /// <summary>
    /// An export processor whose BaseExporter comes from an Azure.Monitor
    /// assembly. BaseExportProcessor keeps it in a protected field.
    /// </summary>
    private static bool WrapsAzureMonitorExporter(BaseProcessor<Activity> processor)
    {
        if (processor is not BaseExportProcessor<Activity>)
        {
            return false;
        }

        var field = typeof(BaseExportProcessor<Activity>).GetField(
            "exporter", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("BaseExportProcessor has no exporter field any more.");
        var exporter = field.GetValue(processor);
        return exporter?.GetType().Assembly.GetName().Name?.StartsWith("Azure.Monitor", StringComparison.Ordinal) == true;
    }

    private static List<BaseProcessor<Activity>> ProcessorChain(TracerProvider provider)
    {
        const BindingFlags any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var root = provider.GetType().GetProperty("Processor", any)?.GetValue(provider) as BaseProcessor<Activity>
            ?? throw new InvalidOperationException($"{provider.GetType().FullName} has no Processor property any more.");

        var flat = new List<BaseProcessor<Activity>>();
        Flatten(root, flat);
        return flat;

        static void Flatten(BaseProcessor<Activity> processor, List<BaseProcessor<Activity>> into)
        {
            if (processor is not CompositeProcessor<Activity>)
            {
                into.Add(processor);
                return;
            }

            // CompositeProcessor keeps a linked list in a private Head field.
            var node = typeof(CompositeProcessor<Activity>).GetField("Head", any)?.GetValue(processor)
                ?? throw new InvalidOperationException("CompositeProcessor has no Head field any more.");
            while (node is not null)
            {
                var value = (BaseProcessor<Activity>)node.GetType().GetField("Value", any)!.GetValue(node)!;
                Flatten(value, into);
                node = node.GetType().GetProperty("Next", any)?.GetValue(node)
                    ?? node.GetType().GetField("Next", any)?.GetValue(node);
            }
        }
    }
}
