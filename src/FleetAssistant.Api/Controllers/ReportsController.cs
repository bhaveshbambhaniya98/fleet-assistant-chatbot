using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/reports")]
public class ReportsController(ReportAgentService reports, ICurrentUser currentUser, IValidator<MonthlyReportRequest> validator) : ControllerBase
{
    /// <summary>Runs the report agent. The result is saved as PendingApproval. Can take several minutes on a local model.</summary>
    [HttpPost("monthly")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<ReportDto> Generate(MonthlyReportRequest request, CancellationToken ct)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        return await reports.GenerateAsync(currentUser.Id, request.Month, ct);
    }

    /// <summary>Admins see every report; other users see approved reports only.</summary>
    [HttpGet]
    public Task<List<ReportDto>> List(CancellationToken ct) => reports.ListAsync(approvedOnly: !User.IsInRole(Roles.Admin), ct);

    [HttpPost("{id:int}/approve")]
    [Authorize(Roles = Roles.Admin)]
    public Task<ReportStatusDto> Approve(int id, CancellationToken ct) => reports.ApproveAsync(id, ct);

    [HttpPost("{id:int}/reject")]
    [Authorize(Roles = Roles.Admin)]
    public Task<ReportStatusDto> Reject(int id, CancellationToken ct) => reports.RejectAsync(id, ct);
}
