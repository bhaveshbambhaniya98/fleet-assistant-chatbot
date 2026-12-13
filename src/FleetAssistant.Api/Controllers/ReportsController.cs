using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize(Roles = Roles.Admin)]
public class ReportsController(ReportAgentService reports, ICurrentUser currentUser, IValidator<MonthlyReportRequest> validator) : ControllerBase
{
    /// <summary>Runs the report agent. The result is saved as PendingApproval. Can take several minutes on a local model.</summary>
    [HttpPost("monthly")]
    public async Task<ReportDto> Generate(MonthlyReportRequest request, CancellationToken ct)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        return await reports.GenerateAsync(currentUser.Id, request.Month, ct);
    }

    [HttpGet]
    public Task<List<ReportDto>> List(CancellationToken ct) => reports.ListAsync(ct);

    [HttpPost("{id:int}/approve")]
    public Task<ReportStatusDto> Approve(int id, CancellationToken ct) => reports.ApproveAsync(id, ct);

    [HttpPost("{id:int}/reject")]
    public Task<ReportStatusDto> Reject(int id, CancellationToken ct) => reports.RejectAsync(id, ct);
}
