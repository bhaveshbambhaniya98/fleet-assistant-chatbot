using System.ComponentModel;
using System.Globalization;
using FleetAssistant.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace FleetAssistant.Api.AI;

/// <summary>
/// Read-only tools the model can call. Every query is written here in C# with EF Core;
/// the model never writes SQL and nothing here inserts, updates or deletes data.
/// </summary>
public class FleetTools(FleetDbContext db, ILogger<FleetTools> logger)
{
    public const int MaxRows = 50;

    public record ToolError(string Error);
    public record FuelUsageResult(string VehicleNo, string FromDate, string ToDate, decimal Litres, decimal Amount, int Entries);
    public record FuelConsumer(string VehicleNo, decimal Litres, decimal Amount);
    public record TripItem(string LrNo, string FromCity, string ToCity, string StartDate, decimal DistanceKm);
    public record TripsResult(string VehicleNo, string FromDate, string ToDate, int Count, decimal TotalKm, List<TripItem> Trips);
    public record EfficiencyResult(string VehicleNo, string FromDate, string ToDate, decimal TotalKm, decimal Litres, decimal? KmPerLitre);
    public record EfficiencyRank(string VehicleNo, decimal TotalKm, decimal Litres, decimal KmPerLitre);
    public record VehicleItem(string VehicleNo, string Type, bool IsActive);
    public record FuelComparison(int Rank, string VehicleNo, decimal Litres, decimal PreviousLitres,
        decimal? ChangePercent, string? FlagReason);

    public IEnumerable<AIFunction> AsAIFunctions() =>
    [
        AIFunctionFactory.Create(GetFuelUsage),
        AIFunctionFactory.Create(GetTopFuelConsumers),
        AIFunctionFactory.Create(GetTripsForVehicle),
        AIFunctionFactory.Create(GetFuelEfficiency),
        AIFunctionFactory.Create(GetFleetEfficiencyRanking),
        AIFunctionFactory.Create(CompareFuelUsage),
        AIFunctionFactory.Create(ListVehicles),
    ];

    /// <summary>Uppercase, without spaces or hyphens: "gj 12 ab-1234" → "GJ12AB1234".</summary>
    public static string NormalizeVehicleNo(string? input) =>
        new string((input ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

    [Description("Total diesel litres, amount (INR) and number of fuel entries for one vehicle in an inclusive date range.")]
    public Task<object> GetFuelUsage(
        [Description("Vehicle number, e.g. GJ12AB1234")] string vehicleNo,
        [Description("Start date, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("End date, inclusive, yyyy-MM-dd")] string toDate,
        CancellationToken ct = default) =>
        Run(nameof(GetFuelUsage), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            var v = await FindVehicle(vehicleNo, ct);
            if (v is null) return NotFound(vehicleNo);
            var q = db.FuelEntries.AsNoTracking()
                .Where(f => f.VehicleId == v.Value.Id && f.EntryDate >= from && f.EntryDate < toExcl);
            var rows = await q.Select(f => new { f.Litres, f.Amount }).ToListAsync(ct);
            return new FuelUsageResult(v.Value.No, D(from), D(toExcl.AddDays(-1)),
                rows.Sum(r => r.Litres), rows.Sum(r => r.Amount), rows.Count);
        });

    [Description("Vehicles that used the most diesel in an inclusive date range, ordered by litres descending.")]
    public Task<object> GetTopFuelConsumers(
        [Description("Start date, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("End date, inclusive, yyyy-MM-dd")] string toDate,
        [Description("How many vehicles to return, 1-20")] int count = 5,
        CancellationToken ct = default) =>
        Run(nameof(GetTopFuelConsumers), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            count = Math.Clamp(count, 1, 20);
            var rows = await db.FuelEntries.AsNoTracking()
                .Where(f => f.EntryDate >= from && f.EntryDate < toExcl)
                .GroupBy(f => f.Vehicle!.VehicleNo)
                .Select(g => new { VehicleNo = g.Key, Litres = g.Sum(x => x.Litres), Amount = g.Sum(x => x.Amount) })
                .ToListAsync(ct);
            return rows.OrderByDescending(r => r.Litres).ThenBy(r => r.VehicleNo).Take(count)
                .Select(r => new FuelConsumer(r.VehicleNo, r.Litres, r.Amount)).ToList();
        });

    [Description("Trips started by one vehicle in an inclusive date range, optionally filtered by origin and/or destination city.")]
    public Task<object> GetTripsForVehicle(
        [Description("Vehicle number, e.g. GJ12AB1234")] string vehicleNo,
        [Description("Start date, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("End date, inclusive, yyyy-MM-dd")] string toDate,
        [Description("Optional origin city, e.g. Ahmedabad")] string? fromCity = null,
        [Description("Optional destination city, e.g. Mumbai")] string? toCity = null,
        CancellationToken ct = default) =>
        Run(nameof(GetTripsForVehicle), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            var v = await FindVehicle(vehicleNo, ct);
            if (v is null) return NotFound(vehicleNo);
            var q = db.Trips.AsNoTracking()
                .Where(t => t.VehicleId == v.Value.Id && t.StartDate >= from && t.StartDate < toExcl);
            if (!string.IsNullOrWhiteSpace(fromCity)) { var c = fromCity.Trim(); q = q.Where(t => t.FromCity == c); }
            if (!string.IsNullOrWhiteSpace(toCity)) { var c = toCity.Trim(); q = q.Where(t => t.ToCity == c); }
            var trips = await q.OrderBy(t => t.StartDate).ToListAsync(ct);
            return new TripsResult(v.Value.No, D(from), D(toExcl.AddDays(-1)), trips.Count, trips.Sum(t => t.DistanceKm),
                trips.Take(MaxRows).Select(t => new TripItem(t.LrNo, t.FromCity, t.ToCity, D(t.StartDate), t.DistanceKm)).ToList());
        });

    [Description("Fuel efficiency (km per litre) of one vehicle: trip km started in the range divided by litres filled in the range.")]
    public Task<object> GetFuelEfficiency(
        [Description("Vehicle number, e.g. GJ12AB1234")] string vehicleNo,
        [Description("Start date, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("End date, inclusive, yyyy-MM-dd")] string toDate,
        CancellationToken ct = default) =>
        Run(nameof(GetFuelEfficiency), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            var v = await FindVehicle(vehicleNo, ct);
            if (v is null) return NotFound(vehicleNo);
            var km = (await db.Trips.AsNoTracking()
                .Where(t => t.VehicleId == v.Value.Id && t.StartDate >= from && t.StartDate < toExcl)
                .Select(t => t.DistanceKm).ToListAsync(ct)).Sum();
            var litres = (await db.FuelEntries.AsNoTracking()
                .Where(f => f.VehicleId == v.Value.Id && f.EntryDate >= from && f.EntryDate < toExcl)
                .Select(f => f.Litres).ToListAsync(ct)).Sum();
            return new EfficiencyResult(v.Value.No, D(from), D(toExcl.AddDays(-1)), km, litres,
                litres == 0 ? null : Math.Round(km / litres, 2));
        });

    [Description("Ranks all vehicles by fuel efficiency (km per litre) in an inclusive date range. Vehicles with no fuel are excluded.")]
    public Task<object> GetFleetEfficiencyRanking(
        [Description("Start date, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("End date, inclusive, yyyy-MM-dd")] string toDate,
        [Description("true to list the least efficient vehicles first")] bool worstFirst = false,
        [Description("How many vehicles to return, 1-50 (default 50)")] int count = MaxRows,
        CancellationToken ct = default) =>
        Run(nameof(GetFleetEfficiencyRanking), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            var km = (await db.Trips.AsNoTracking()
                    .Where(t => t.StartDate >= from && t.StartDate < toExcl)
                    .Select(t => new { t.Vehicle!.VehicleNo, t.DistanceKm }).ToListAsync(ct))
                .GroupBy(x => x.VehicleNo).ToDictionary(g => g.Key, g => g.Sum(x => x.DistanceKm));
            var litres = (await db.FuelEntries.AsNoTracking()
                    .Where(f => f.EntryDate >= from && f.EntryDate < toExcl)
                    .Select(f => new { f.Vehicle!.VehicleNo, f.Litres }).ToListAsync(ct))
                .GroupBy(x => x.VehicleNo).ToDictionary(g => g.Key, g => g.Sum(x => x.Litres));
            var ranked = litres.Where(l => l.Value > 0)
                .Select(l => new EfficiencyRank(l.Key, km.GetValueOrDefault(l.Key), l.Value,
                    Math.Round(km.GetValueOrDefault(l.Key) / l.Value, 2)));
            ranked = worstFirst
                ? ranked.OrderBy(r => r.KmPerLitre).ThenBy(r => r.VehicleNo)
                : ranked.OrderByDescending(r => r.KmPerLitre).ThenBy(r => r.VehicleNo);
            return ranked.Take(Math.Clamp(count, 1, MaxRows)).ToList();
        });

    [Description("Top diesel consumers in a period, each with its litres in a comparison period and the percentage change " +
                 "(computed for you). previousLitres is 0 and changePercent null when the vehicle had no fuel in the comparison period. " +
                 "flagReason is set when litres rose more than 20%.")]
    public Task<object> CompareFuelUsage(
        [Description("Period start, inclusive, yyyy-MM-dd")] string fromDate,
        [Description("Period end, inclusive, yyyy-MM-dd")] string toDate,
        [Description("Comparison period start, inclusive, yyyy-MM-dd")] string previousFromDate,
        [Description("Comparison period end, inclusive, yyyy-MM-dd")] string previousToDate,
        [Description("How many top vehicles to return, 1-20")] int count = 10,
        CancellationToken ct = default) =>
        Run(nameof(CompareFuelUsage), async () =>
        {
            if (!TryRange(fromDate, toDate, out var from, out var toExcl, out var err)) return err!;
            if (!TryRange(previousFromDate, previousToDate, out var prevFrom, out var prevToExcl, out err)) return err!;
            var current = await LitresByVehicle(from, toExcl, ct);
            var previous = await LitresByVehicle(prevFrom, prevToExcl, ct);
            return current.OrderByDescending(c => c.Value).ThenBy(c => c.Key).Take(Math.Clamp(count, 1, 20))
                .Select((c, i) =>
                {
                    var prev = previous.GetValueOrDefault(c.Key);
                    decimal? change = prev == 0 ? null : Math.Round((c.Value - prev) / prev * 100, 1);
                    return new FuelComparison(i + 1, c.Key, c.Value, prev, change,
                        change > 20 ? $"Litres up {change}% month on month ({prev} L to {c.Value} L)" : null);
                }).ToList();
        });

    private async Task<Dictionary<string, decimal>> LitresByVehicle(DateTime from, DateTime toExclusive, CancellationToken ct) =>
        (await db.FuelEntries.AsNoTracking()
            .Where(f => f.EntryDate >= from && f.EntryDate < toExclusive)
            .Select(f => new { f.Vehicle!.VehicleNo, f.Litres })
            .ToListAsync(ct))
        .GroupBy(x => x.VehicleNo).ToDictionary(g => g.Key, g => g.Sum(x => x.Litres));

    [Description("Lists fleet vehicles, optionally filtered by type (Truck, Trailer, Tanker).")]
    public Task<object> ListVehicles(
        [Description("Optional vehicle type, e.g. Truck")] string? type = null,
        CancellationToken ct = default) =>
        Run(nameof(ListVehicles), async () =>
        {
            var q = db.Vehicles.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(type)) { var t = type.Trim(); q = q.Where(v => v.Type == t); }
            return await q.OrderBy(v => v.VehicleNo).Take(MaxRows)
                .Select(v => new VehicleItem(v.VehicleNo, v.Type, v.IsActive)).ToListAsync(ct);
        });

    private async Task<object> Run(string tool, Func<Task<object>> body)
    {
        try { return await body(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Tool {Tool} failed", tool);
            return new ToolError($"Could not load data for {tool}.");
        }
    }

    private async Task<(int Id, string No)?> FindVehicle(string vehicleNo, CancellationToken ct)
    {
        var no = NormalizeVehicleNo(vehicleNo);
        if (no.Length == 0) return null;
        var v = await db.Vehicles.AsNoTracking().Where(x => x.VehicleNo == no)
            .Select(x => new { x.Id, x.VehicleNo }).FirstOrDefaultAsync(ct);
        return v is null ? null : (v.Id, v.VehicleNo);
    }

    private static ToolError NotFound(string vehicleNo) => new($"Vehicle '{vehicleNo}' not found.");

    private static string D(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Parses an inclusive day range into [from, toExclusive).</summary>
    internal static bool TryRange(string fromDate, string toDate, out DateTime from, out DateTime toExclusive, out ToolError? error)
    {
        toExclusive = default; error = null;
        string[] formats = ["yyyy-MM-dd", "yyyy-M-d"];
        if (!DateTime.TryParseExact(fromDate?.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out from) ||
            !DateTime.TryParseExact(toDate?.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var to))
        {
            error = new ToolError("Dates must be in yyyy-MM-dd format.");
            return false;
        }
        if (to < from) { error = new ToolError("toDate must be on or after fromDate."); return false; }
        toExclusive = to.Date.AddDays(1);
        from = from.Date;
        return true;
    }
}
