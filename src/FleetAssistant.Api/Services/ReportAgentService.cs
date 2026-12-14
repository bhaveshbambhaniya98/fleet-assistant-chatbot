using System.Diagnostics;
using System.Globalization;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using Microsoft.Agents.AI;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace FleetAssistant.Api.Services;

/// <summary>
/// Runs the monthly report agent (Microsoft Agent Framework) and manages the human approval step:
/// a generated report is only a draft (PendingApproval) until an Admin approves or rejects it.
/// </summary>
public class ReportAgentService(
    FleetDbContext db,
    IChatClient chatClient,
    FleetTools fleetTools,
    IOptions<AiOptions> aiOptions,
    TimeProvider time,
    ILogger<ReportAgentService> logger)
{
    public async Task<ReportDto> GenerateAsync(int userId, string month, CancellationToken ct)
    {
        var monthStart = DateTime.ParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture);
        var agent = CreateAgent(monthStart);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(aiOptions.Value.ReportTimeoutSeconds));
        var sw = Stopwatch.StartNew();
        AgentResponse response;
        try
        {
            response = await agent.RunAsync($"Produce the monthly fuel report for {month}.", cancellationToken: timeout.Token);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
                                   ex is OperationCanceledException or System.ClientModel.ClientResultException or HttpRequestException)
        {
            logger.LogError(ex, "Report agent failed for {Month}", month);
            throw new AiUnavailableException(ex);
        }

        var tools = response.Messages.SelectMany(m => m.Contents).OfType<FunctionCallContent>().Select(c => c.Name).ToList();
        logger.LogInformation("Report {Month} by user {UserId}: tools [{Tools}], {Ms} ms, tokens in/out {In}/{Out}",
            month, userId, string.Join(",", tools), sw.ElapsedMilliseconds, response.Usage?.InputTokenCount, response.Usage?.OutputTokenCount);

        if (string.IsNullOrWhiteSpace(response.Text))
            throw new AiUnavailableException();

        var report = new Report
        {
            Month = month,
            Content = response.Text.Trim(),
            Status = ReportStatus.PendingApproval,
            CreatedByUserId = userId,
            CreatedAt = time.GetUtcNow().UtcDateTime,
        };
        db.Reports.Add(report);
        await db.SaveChangesAsync(CancellationToken.None);
        return ToDto(report);
    }

    /// <summary>
    /// The agent gets the read-only fleet tools. The registered IChatClient already invokes functions,
    /// so the agent uses it as is instead of adding its own decorators.
    /// </summary>
    public AIAgent CreateAgent(DateTime monthStart) => chatClient.AsAIAgent(new ChatClientAgentOptions
    {
        Name = "ReportAgent",
        Description = "Writes the monthly fleet fuel report from tool data.",
        ChatOptions = new ChatOptions
        {
            Instructions = ReportPrompts.Instructions(monthStart),
            Tools = [.. fleetTools.AsAIFunctions()],
        },
        UseProvidedChatClientAsIs = true,
    });

    public async Task<List<ReportDto>> ListAsync(bool approvedOnly, CancellationToken ct)
    {
        var query = db.Reports.AsNoTracking();
        if (approvedOnly) query = query.Where(r => r.Status == ReportStatus.Approved);
        return (await query.OrderByDescending(r => r.CreatedAt).ToListAsync(ct)).Select(ToDto).ToList();
    }

    public Task<ReportStatusDto> ApproveAsync(int id, CancellationToken ct) => ReviewAsync(id, ReportStatus.Approved, ct);
    public Task<ReportStatusDto> RejectAsync(int id, CancellationToken ct) => ReviewAsync(id, ReportStatus.Rejected, ct);

    /// <summary>Only a PendingApproval report can be reviewed; a decision is final.</summary>
    private async Task<ReportStatusDto> ReviewAsync(int id, string status, CancellationToken ct)
    {
        var report = await db.Reports.FirstOrDefaultAsync(r => r.Id == id, ct)
                     ?? throw new NotFoundException("Report not found.");
        if (report.Status != ReportStatus.PendingApproval)
            throw new ConflictException($"This report has already been {report.Status.ToLowerInvariant()}.");
        report.Status = status;
        report.ReviewedAt = time.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
        return new ReportStatusDto(report.Id, report.Status);
    }

    private static ReportDto ToDto(Report r) => new(r.Id, r.Month, r.Content, r.Status, r.CreatedAt, r.ReviewedAt);
}
