using Azure.Monitor.OpenTelemetry.AspNetCore;
using OpenTelemetry.Trace;

namespace BrainHarbor.Web.Telemetry;

/// <summary>
/// Application Insights wiring (WI-584). Dan's ask: traffic and unique
/// visitors. /privacy was rewritten to say exactly what this collects.
///
/// Off unless <see cref="ConnectionStringKey"/> is configured, which only
/// production sets — dev and every test run send nothing.
///
/// What keeps the /privacy wording true:
/// - <see cref="QueryStringScrubber"/> strips query strings server-side
///   (the /trials ZIP and the ClinicalTrials.gov geo filter).
/// - <c>wwwroot/js/telemetry.js</c> strips them client-side, turns off
///   ajax/fetch capture, and sets no cookies for a browser in a Europe/*
///   time zone.
/// - Live Metrics is off: it streams sample requests to the portal through
///   its own path, and nothing here promises it honours the scrubber.
/// - <c>System.Net.Http.HttpClient</c> logs are raised to Warning in
///   appsettings.json: at Information they log the ClinicalTrials.gov URL,
///   and ILogger output is exported. The query is masked there today only by
///   a .NET default (<c>System.Net.Http.DisableUriRedaction</c>).
/// - Never switch on the App Service portal's "Application Insights" toggle
///   (<c>ApplicationInsightsAgent_EXTENSION_VERSION</c>): the codeless agent
///   would collect alongside this and bypass the scrubber.
/// - IP addresses are not stored: Application Insights masks them at
///   ingestion by default (it keeps only the derived city/region), and we do
///   not turn that off.
/// - The cost cap lives on the Azure resources (0.15 GB/day, under the free
///   5 GB/month), not here.
/// </summary>
public static class TelemetrySetup
{
    /// <summary>The App Service setting Azure's own tooling uses.</summary>
    public const string ConnectionStringKey = "APPLICATIONINSIGHTS_CONNECTION_STRING";

    /// <summary>
    /// Test-only off switch for the SERVER half (the browser script still
    /// renders). The Playwright factory runs two hosts in one process; two
    /// Azure Monitor tracer providers then both sample the same request
    /// Activity and the second throws ("already contains item with same key
    /// 'microsoft.sample_rate'"), which kills the response. Production runs
    /// one host and never sets this.
    /// </summary>
    public const string ServerSideKey = "Telemetry:ServerSide";

    public static string? ConnectionString(IConfiguration configuration) =>
        configuration[ConnectionStringKey] is { Length: > 0 } value ? value : null;

    /// <summary>
    /// Pages that get the browser script. The admin area and the dev pages are
    /// Dan, not readers — counting him would only blur the numbers.
    /// </summary>
    public static bool TracksInBrowser(PathString path) =>
        !path.StartsWithSegments("/admin", StringComparison.OrdinalIgnoreCase)
        && !path.StartsWithSegments("/dev", StringComparison.OrdinalIgnoreCase);

    public static WebApplicationBuilder AddBrainHarborTelemetry(this WebApplicationBuilder builder)
    {
        var connectionString = ConnectionString(builder.Configuration);
        if (connectionString is null || !builder.Configuration.GetValue(ServerSideKey, true))
        {
            return builder;
        }

        // Before UseAzureMonitor: processors run in registration order, and the
        // scrubber must see each span before the exporter does.
        builder.Services.ConfigureOpenTelemetryTracerProvider(
            tracing => tracing.AddProcessor(new QueryStringScrubber()));

        builder.Services.AddOpenTelemetry().UseAzureMonitor(options =>
        {
            options.ConnectionString = connectionString;
            options.EnableLiveMetrics = false;
            // Nothing written to the App Service disk; a failed batch is
            // dropped rather than retried from local files.
            options.DisableOfflineStorage = true;
        });

        return builder;
    }
}
