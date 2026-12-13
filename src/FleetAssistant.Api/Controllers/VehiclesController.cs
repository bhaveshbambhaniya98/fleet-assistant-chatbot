using FleetAssistant.Api.Data;
using FleetAssistant.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/vehicles")]
public class VehiclesController(FleetDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<VehicleDto>> List(CancellationToken ct) =>
        db.Vehicles.AsNoTracking().OrderBy(v => v.VehicleNo)
            .Select(v => new VehicleDto(v.Id, v.VehicleNo, v.Type)).ToListAsync(ct);
}
