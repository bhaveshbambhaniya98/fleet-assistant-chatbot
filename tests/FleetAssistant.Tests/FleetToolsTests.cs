using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace FleetAssistant.Tests;

public class FleetToolsTests
{
    private static FleetTools CreateTools()
    {
        var db = new FleetDbContext(new DbContextOptionsBuilder<FleetDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var a = new Vehicle { VehicleNo = "GJ12AB1234", Type = "Truck" };
        var b = new Vehicle { VehicleNo = "GJ01CD5678", Type = "Tanker" };
        var c = new Vehicle { VehicleNo = "GJ05EF0001", Type = "Truck" };
        db.Vehicles.AddRange(a, b, c);
        db.Trips.Add(new Trip { Vehicle = a, LrNo = "LR1", FromCity = "Ahmedabad", ToCity = "Mumbai", StartDate = new DateTime(2026, 11, 5), DistanceKm = 500 });
        db.FuelEntries.AddRange(
            new FuelEntry { Vehicle = a, PumpName = "P", Litres = 100, Amount = 9000, EntryDate = new DateTime(2026, 11, 1, 8, 0, 0) },
            new FuelEntry { Vehicle = a, PumpName = "P", Litres = 50.5m, Amount = 4600, EntryDate = new DateTime(2026, 11, 30, 23, 0, 0) },
            new FuelEntry { Vehicle = a, PumpName = "P", Litres = 999, Amount = 1, EntryDate = new DateTime(2026, 12, 1) },
            new FuelEntry { Vehicle = b, PumpName = "P", Litres = 300, Amount = 27000, EntryDate = new DateTime(2026, 11, 10) });
        db.SaveChanges();
        return new FleetTools(db, NullLogger<FleetTools>.Instance);
    }

    [Fact]
    public async Task GetFuelUsage_SumsInclusiveRange()
    {
        var r = Assert.IsType<FleetTools.FuelUsageResult>(await CreateTools().GetFuelUsage("GJ12AB1234", "2026-11-01", "2026-11-30"));
        Assert.Equal(150.5m, r.Litres);
        Assert.Equal(13600m, r.Amount);
        Assert.Equal(2, r.Entries);
    }

    [Fact]
    public async Task GetFuelUsage_UnknownVehicle_ReturnsNotFound()
    {
        var r = Assert.IsType<FleetTools.ToolError>(await CreateTools().GetFuelUsage("XX00", "2026-11-01", "2026-11-30"));
        Assert.Contains("not found", r.Error);
    }

    [Fact]
    public async Task VehicleNumber_IsNormalised()
    {
        var r = Assert.IsType<FleetTools.FuelUsageResult>(await CreateTools().GetFuelUsage("gj 12 ab-1234", "2026-11-01", "2026-11-30"));
        Assert.Equal("GJ12AB1234", r.VehicleNo);
    }

    [Fact]
    public async Task GetTopFuelConsumers_OrdersAndRespectsCount()
    {
        var r = Assert.IsType<List<FleetTools.FuelConsumer>>(await CreateTools().GetTopFuelConsumers("2026-11-01", "2026-11-30", 1));
        Assert.Equal("GJ01CD5678", Assert.Single(r).VehicleNo);
    }

    [Fact]
    public async Task GetFuelEfficiency_NoFuel_ReturnsNullKmPerLitre()
    {
        var r = Assert.IsType<FleetTools.EfficiencyResult>(await CreateTools().GetFuelEfficiency("GJ05EF0001", "2026-11-01", "2026-11-30"));
        Assert.Null(r.KmPerLitre);
    }
}
