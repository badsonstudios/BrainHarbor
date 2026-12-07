using BrainHarbor.Traffic.Classification;
using BrainHarbor.Traffic.Components;
using BrainHarbor.Traffic.Data;

// BrainHarbor traffic dashboard (WI-587) — a LOCAL tool. Reads App Insights
// with your `az login`; never deployed. Run: dotnet run --project tools/BrainHarbor.Traffic
// `--check` prints a text summary and exits (handy when the UI is not needed).

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<TrafficOptions>(builder.Configuration.GetSection(TrafficOptions.Section));
builder.Services.AddSingleton<TrafficService>();
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

var app = builder.Build();

if (args.Contains("--check"))
{
    var snapshot = await app.Services.GetRequiredService<TrafficService>().LoadAsync();
    var last30 = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30));
    Console.WriteLine($"Readers (30d): {snapshot.ReaderTotals.VisitorsFor(30)} visitors, {snapshot.ReaderTotals.For(30)} page views");
    foreach (var group in snapshot.Requests.Where(r => r.Day >= last30).GroupBy(r => r.Verdict.Class).OrderBy(g => g.Key))
    {
        Console.WriteLine($"  {TrafficClassInfo.Label(group.Key),-28} {group.Sum(r => r.Requests),8:N0} requests");
    }
    Console.WriteLine($"Probed paths: {snapshot.ProbedPaths.Count}, top pages: {snapshot.TopPages.Count}, places: {snapshot.Places.Count}");
    return;
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
