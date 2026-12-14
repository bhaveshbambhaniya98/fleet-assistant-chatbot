using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using FleetAssistant.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace FleetAssistant.Tests;

public class ReportAgentServiceTests
{
    private readonly FleetDbContext _db = new(new DbContextOptionsBuilder<FleetDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Mock<IChatClient> _client = new();
    private readonly int _adminId;
    private ChatOptions? _sentOptions;

    public ReportAgentServiceTests()
    {
        var admin = new User { Name = "Admin", Email = "admin@x", PasswordHash = "h", Role = Roles.Admin };
        _db.Users.Add(admin);
        _db.SaveChanges();
        _adminId = admin.Id;
    }

    private ReportAgentService Service() => new(_db, _client.Object, new FleetTools(_db, NullLogger<FleetTools>.Instance),
        MsOptions.Create(new AiOptions { ReportTimeoutSeconds = 30 }), TimeProvider.System, NullLogger<ReportAgentService>.Instance);

    private void AgentAnswers(string markdown) =>
        _client.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<ChatMessage>, ChatOptions?, CancellationToken>((_, o, _) => _sentOptions = o)
            .ReturnsAsync(new ChatResponse(new ChatMessage(ChatRole.Assistant, markdown)));

    private async Task<int> GenerateAsync(string month = "2026-11")
    {
        AgentAnswers("# Fuel report 2026-11\n\nSummary.");
        return (await Service().GenerateAsync(_adminId, month, CancellationToken.None)).Id;
    }

    [Fact]
    public async Task Generate_SavesReportAsPendingApproval()
    {
        var id = await GenerateAsync();

        var report = await _db.Reports.SingleAsync(r => r.Id == id);
        Assert.Equal(("2026-11", ReportStatus.PendingApproval, _adminId), (report.Month, report.Status, report.CreatedByUserId));
        Assert.Equal("# Fuel report 2026-11\n\nSummary.", report.Content);
        Assert.Null(report.ReviewedAt);
    }

    [Fact]
    public async Task Agent_GetsFleetToolsAndExactDateRanges()
    {
        await GenerateAsync("2026-03");

        Assert.NotNull(_sentOptions);
        Assert.Contains(_sentOptions!.Tools!, t => t.Name == nameof(FleetTools.CompareFuelUsage));
        Assert.Contains(_sentOptions.Tools!, t => t.Name == nameof(FleetTools.GetFleetEfficiencyRanking));
        Assert.Contains("fromDate 2026-03-01, toDate 2026-03-31", _sentOptions.Instructions);
        Assert.Contains("previousFromDate 2026-02-01, previousToDate 2026-02-28", _sentOptions.Instructions);
    }

    [Fact]
    public async Task Approve_ThenStatusIsFinal()
    {
        var id = await GenerateAsync();

        var result = await Service().ApproveAsync(id, CancellationToken.None);

        Assert.Equal(ReportStatus.Approved, result.Status);
        Assert.NotNull((await _db.Reports.SingleAsync()).ReviewedAt);
        await Assert.ThrowsAsync<ConflictException>(() => Service().RejectAsync(id, CancellationToken.None));
        Assert.Equal(ReportStatus.Approved, (await _db.Reports.SingleAsync()).Status);
    }

    [Fact]
    public async Task Reject_KeepsReportStoredAsRejected()
    {
        var id = await GenerateAsync();

        await Service().RejectAsync(id, CancellationToken.None);

        var report = await _db.Reports.SingleAsync();
        Assert.Equal(ReportStatus.Rejected, report.Status);
        Assert.Equal("# Fuel report 2026-11\n\nSummary.", report.Content);
        await Assert.ThrowsAsync<ConflictException>(() => Service().ApproveAsync(id, CancellationToken.None));
    }

    [Fact]
    public async Task Review_UnknownReport_ThrowsNotFound() =>
        await Assert.ThrowsAsync<NotFoundException>(() => Service().ApproveAsync(42, CancellationToken.None));

    [Fact]
    public async Task AiFailure_ThrowsUnavailable_AndSavesNothing()
    {
        _client.Setup(c => c.GetResponseAsync(It.IsAny<IEnumerable<ChatMessage>>(), It.IsAny<ChatOptions?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("connection refused"));

        await Assert.ThrowsAsync<AiUnavailableException>(() => Service().GenerateAsync(_adminId, "2026-11", CancellationToken.None));
        Assert.Empty(_db.Reports);
    }

    [Fact]
    public async Task List_ApprovedOnly_HidesPendingAndRejectedReports()
    {
        var approved = await GenerateAsync("2026-09");
        var rejected = await GenerateAsync("2026-10");
        var pending = await GenerateAsync("2026-11");
        await Service().ApproveAsync(approved, CancellationToken.None);
        await Service().RejectAsync(rejected, CancellationToken.None);

        var forEmployee = await Service().ListAsync(approvedOnly: true, CancellationToken.None);
        var forAdmin = await Service().ListAsync(approvedOnly: false, CancellationToken.None);

        Assert.Equal([approved], forEmployee.Select(r => r.Id));
        Assert.Equal(3, forAdmin.Count);
        Assert.Contains(forAdmin, r => r.Id == pending);
    }
}
