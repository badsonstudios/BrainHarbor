using BrainHarbor.Traffic.Classification;

namespace BrainHarbor.Traffic.Data;

/// <summary>Server requests for one day, one user agent and one kind of path.</summary>
public sealed record RequestBucket(DateOnly Day, string UserAgent, bool Tagged, string Kind, long Requests, long Errors)
{
    /// <summary>Probe paths are scanners whatever the UA says; untagged rows predate WI-586.</summary>
    public UserAgentVerdict Verdict { get; } =
        Kind == "probe" ? new(TrafficClass.Scanner, "Probing paths")
        : !Tagged ? new(TrafficClass.Unknown, "Before tracking")
        : UserAgentClassifier.Classify(UserAgent);
}

/// <summary>Readers' page views (the browser ran our script) for one day.</summary>
public sealed record ReaderDay(DateOnly Day, long PageViews, long Visitors);

/// <summary>A count over the three ranges the dashboard offers.</summary>
public sealed record Ranged(string Key, long Last7, long Last30, long Last90, long Visitors7 = 0, long Visitors30 = 0, long Visitors90 = 0)
{
    public long For(int days) => days <= 7 ? Last7 : days <= 30 ? Last30 : Last90;
    public long VisitorsFor(int days) => days <= 7 ? Visitors7 : days <= 30 ? Visitors30 : Visitors90;
}

public sealed record TrafficSnapshot(
    DateTimeOffset LoadedAt,
    IReadOnlyList<RequestBucket> Requests,
    IReadOnlyList<ReaderDay> Readers,
    Ranged ReaderTotals,
    IReadOnlyList<Ranged> TopPages,
    IReadOnlyList<Ranged> Places,
    IReadOnlyList<Ranged> Browsers,
    IReadOnlyList<Ranged> ProbedPaths);
