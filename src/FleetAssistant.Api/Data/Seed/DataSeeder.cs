using FleetAssistant.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FleetAssistant.Api.Data.Seed;

/// <summary>Fictional, repeatable development data. Runs only when Vehicles is empty.</summary>
public static class DataSeeder
{
    public const string DevPassword = "Password@123";

    private static readonly string[] Cities =
        ["Ahmedabad", "Mumbai", "Surat", "Vadodara", "Rajkot", "Bhuj", "Pune", "Jaipur", "Indore", "Delhi"];

    // Approximate road distances (km) between city pairs. Key order matches Cities index order.
    private static readonly Dictionary<(string, string), int> Distances = new()
    {
        [("Ahmedabad", "Mumbai")] = 530, [("Ahmedabad", "Surat")] = 265, [("Ahmedabad", "Vadodara")] = 150,
        [("Ahmedabad", "Rajkot")] = 215, [("Ahmedabad", "Bhuj")] = 335, [("Ahmedabad", "Pune")] = 660,
        [("Ahmedabad", "Jaipur")] = 675, [("Ahmedabad", "Indore")] = 400, [("Ahmedabad", "Delhi")] = 950,
        [("Mumbai", "Surat")] = 285, [("Mumbai", "Vadodara")] = 400, [("Mumbai", "Rajkot")] = 750,
        [("Mumbai", "Bhuj")] = 860, [("Mumbai", "Pune")] = 150, [("Mumbai", "Jaipur")] = 1150,
        [("Mumbai", "Indore")] = 590, [("Mumbai", "Delhi")] = 1400,
        [("Surat", "Vadodara")] = 155, [("Surat", "Rajkot")] = 480, [("Surat", "Bhuj")] = 600,
        [("Surat", "Pune")] = 420, [("Surat", "Jaipur")] = 940, [("Surat", "Indore")] = 450, [("Surat", "Delhi")] = 1200,
        [("Vadodara", "Rajkot")] = 360, [("Vadodara", "Bhuj")] = 480, [("Vadodara", "Pune")] = 560,
        [("Vadodara", "Jaipur")] = 790, [("Vadodara", "Indore")] = 330, [("Vadodara", "Delhi")] = 1050,
        [("Rajkot", "Bhuj")] = 230, [("Rajkot", "Pune")] = 890, [("Rajkot", "Jaipur")] = 850,
        [("Rajkot", "Indore")] = 610, [("Rajkot", "Delhi")] = 1150,
        [("Bhuj", "Pune")] = 1000, [("Bhuj", "Jaipur")] = 830, [("Bhuj", "Indore")] = 730, [("Bhuj", "Delhi")] = 1130,
        [("Pune", "Jaipur")] = 1180, [("Pune", "Indore")] = 590, [("Pune", "Delhi")] = 1400,
        [("Jaipur", "Indore")] = 590, [("Jaipur", "Delhi")] = 280,
        [("Indore", "Delhi")] = 810,
    };

    private static readonly string[] Pumps =
    [
        "Bhuj Highway Pump", "Ahmedabad Ring Road Pump", "Surat NH48 Fuel Point",
        "Vadodara Expressway Pump", "Rajkot Bypass Pump", "Mumbai Western Express Pump",
    ];

    // Vehicles with these indexes burn noticeably more fuel per km.
    private static readonly HashSet<int> InefficientVehicles = [3, 11, 17];

    public static async Task SeedAsync(FleetDbContext db, CancellationToken ct = default)
    {
        if (await db.Vehicles.AnyAsync(ct)) return;

        var rng = new Random(42);
        var now = DateTime.UtcNow;
        var hasher = new PasswordHasher<User>();

        if (!await db.Users.AnyAsync(ct))
        {
            foreach (var (name, email, role) in new[]
                     {
                         ("Admin User", "admin@fleet.local", Roles.Admin),
                         ("Employee User", "employee@fleet.local", Roles.Employee),
                     })
            {
                var u = new User { Name = name, Email = email, Role = role, CreatedAt = now };
                u.PasswordHash = hasher.HashPassword(u, DevPassword);
                db.Users.Add(u);
            }
        }

        string[] types = ["Truck", "Truck", "Trailer", "Tanker"];
        string[] rtos = ["01", "05", "06", "12", "03", "18"];
        var vehicles = new List<Vehicle>();
        var usedNos = new HashSet<string>();
        for (var i = 0; i < 20; i++)
        {
            string no;
            do
            {
                no = $"GJ{rtos[rng.Next(rtos.Length)]}{(char)('A' + rng.Next(26))}{(char)('A' + rng.Next(26))}{rng.Next(1000, 10000)}";
            } while (!usedNos.Add(no));
            if (i == 0) { no = "GJ12AB1234"; usedNos.Add(no); }
            if (i == 1) { no = "GJ01CD5678"; usedNos.Add(no); }
            var type = types[rng.Next(types.Length)];
            vehicles.Add(new Vehicle
            {
                VehicleNo = no,
                Type = type,
                CapacityTons = type switch { "Trailer" => 32, "Tanker" => 24, _ => rng.Next(10, 21) },
                IsActive = i != 19,
            });
        }
        db.Vehicles.AddRange(vehicles);

        var start = now.Date.AddMonths(-6);
        var totalDays = (now.Date - start).Days;
        var trips = new List<Trip>();
        var fuel = new List<FuelEntry>();
        for (var t = 0; t < 300; t++)
        {
            var vIndex = rng.Next(vehicles.Count - 1); // inactive last vehicle gets no trips
            var vehicle = vehicles[vIndex];
            var from = Cities[rng.Next(Cities.Length)];
            string to;
            do { to = Cities[rng.Next(Cities.Length)]; } while (to == from);
            var baseKm = Distances.TryGetValue((from, to), out var d) ? d : Distances[(to, from)];
            var km = Math.Round((decimal)(baseKm * (0.95 + rng.NextDouble() * 0.10)), 2);
            var startDate = start.AddDays(rng.Next(totalDays)).AddHours(rng.Next(5, 20));
            var hours = (double)km / 45.0 + rng.Next(2, 8);
            DateTime? endDate = startDate.AddHours(hours) > now ? null : startDate.AddHours(hours);

            var trip = new Trip
            {
                Vehicle = vehicle,
                LrNo = $"LR{startDate:yyMM}{t + 1:D4}",
                FromCity = from,
                ToCity = to,
                StartDate = startDate,
                EndDate = endDate,
                DistanceKm = km,
            };
            trips.Add(trip);

            var kmpl = InefficientVehicles.Contains(vIndex) ? 2.0 + rng.NextDouble() * 0.3 : 3.0 + rng.NextDouble() * 0.6;
            var tripLitres = (double)km / kmpl;
            // Roughly one fill per 70 litres burned (1-4 per trip) gives about 1,000 entries.
            var entries = Math.Clamp((int)Math.Ceiling(tripLitres / 70.0), 1, 4);
            for (var e = 0; e < entries; e++)
            {
                var litres = Math.Round((decimal)Math.Clamp(tripLitres / entries, 80, 400), 2);
                var price = (decimal)(88 + rng.NextDouble() * 8);
                fuel.Add(new FuelEntry
                {
                    Vehicle = vehicle,
                    Trip = trip,
                    PumpName = Pumps[rng.Next(Pumps.Length)],
                    Litres = litres,
                    Amount = Math.Round(litres * price, 2),
                    EntryDate = startDate.AddHours(hours * e / entries),
                });
            }
        }
        db.Trips.AddRange(trips);
        db.FuelEntries.AddRange(fuel);
        await db.SaveChangesAsync(ct);
    }
}
