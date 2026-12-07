using Azure.Identity;
using Azure.Monitor.Query;
using Azure.Monitor.Query.Models;

namespace BrainHarbor.Traffic.Data;

public sealed class TrafficOptions
{
    public const string Section = "Traffic";

    /// <summary>Log Analytics workspace ID (the GUID "customerId", not the resource ID).</summary>
    public string WorkspaceId { get; set; } = "";

    public string TenantId { get; set; } = "";
}

/// <summary>
/// Reads BrainHarbor's App Insights data with the developer's own `az login`.
/// Nothing is stored locally; each Refresh re-queries.
/// </summary>
public sealed class TrafficService
{
    private readonly LogsQueryClient _client;
    private readonly TrafficOptions _options;

    public TrafficService(Microsoft.Extensions.Options.IOptions<TrafficOptions> options)
    {
        _options = options.Value;
        _client = new LogsQueryClient(new AzureCliCredential(new AzureCliCredentialOptions
        {
            TenantId = string.IsNullOrWhiteSpace(_options.TenantId) ? null : _options.TenantId,
        }));
    }

    public async Task<TrafficSnapshot> LoadAsync(CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_options.WorkspaceId))
        {
            throw new InvalidOperationException("Traffic:WorkspaceId is not set in appsettings.json.");
        }

        var requests = QueryAsync(TrafficQueries.Requests, cancellationToken);
        var probes = QueryAsync(TrafficQueries.ProbedPaths, cancellationToken);
        var days = QueryAsync(TrafficQueries.ReaderDays, cancellationToken);
        var totals = QueryAsync(TrafficQueries.ReaderTotals, cancellationToken);
        var pages = QueryAsync(TrafficQueries.TopPages, cancellationToken);
        var places = QueryAsync(TrafficQueries.Places, cancellationToken);
        var browsers = QueryAsync(TrafficQueries.Browsers, cancellationToken);
        await Task.WhenAll(requests, probes, days, totals, pages, places, browsers);

        return new TrafficSnapshot(
            DateTimeOffset.Now,
            (await requests).Select(r => new RequestBucket(
                Day(r, "day"), r.GetString("ua") ?? "", r.GetBoolean("tagged") ?? false,
                r.GetString("pathKind") ?? "page", r.GetInt64("n") ?? 0, r.GetInt64("errors") ?? 0)).ToList(),
            (await days).Select(r => new ReaderDay(Day(r, "day"), r.GetInt64("pageViews") ?? 0, r.GetInt64("visitors") ?? 0))
                .OrderBy(d => d.Day).ToList(),
            (await totals).Select(ToRanged).FirstOrDefault() ?? new Ranged("all", 0, 0, 0),
            (await pages).Select(ToRanged).ToList(),
            (await places).Select(ToRanged).ToList(),
            (await browsers).Select(ToRanged).ToList(),
            (await probes).Select(r => new Ranged(r.GetString("p") ?? "", r.GetInt64("d7") ?? 0, r.GetInt64("d30") ?? 0, r.GetInt64("d90") ?? 0)).ToList());
    }

    private async Task<IReadOnlyList<LogsTableRow>> QueryAsync(string kql, CancellationToken cancellationToken)
    {
        var response = await _client.QueryWorkspaceAsync(
            _options.WorkspaceId, kql, new QueryTimeRange(TimeSpan.FromDays(TrafficQueries.Days + 1)),
            cancellationToken: cancellationToken);
        return response.Value.Table.Rows;
    }

    private static DateOnly Day(LogsTableRow row, string column) =>
        DateOnly.FromDateTime((row.GetDateTimeOffset(column) ?? DateTimeOffset.MinValue).UtcDateTime);

    private static Ranged ToRanged(LogsTableRow r) => new(
        r.GetString("key") ?? "",
        r.GetInt64("d7") ?? 0, r.GetInt64("d30") ?? 0, r.GetInt64("d90") ?? 0,
        r.GetInt64("v7") ?? 0, r.GetInt64("v30") ?? 0, r.GetInt64("v90") ?? 0);
}
