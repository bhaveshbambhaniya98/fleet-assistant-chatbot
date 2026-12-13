using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Validators;
using Microsoft.Extensions.Time.Testing;

namespace FleetAssistant.Tests;

public class ValidatorTests
{
    private readonly ChatRequestValidator _chat = new();

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Message_Empty_IsInvalid(string? message) =>
        Assert.False(_chat.Validate(new ChatRequest(null, message!)).IsValid);

    [Fact]
    public void Message_LengthLimit_AppliesAfterTrimming()
    {
        Assert.True(_chat.Validate(new ChatRequest(null, "  " + new string('a', 2000) + "  ")).IsValid);
        Assert.False(_chat.Validate(new ChatRequest(null, new string('a', 2001))).IsValid);
    }

    [Theory]
    [InlineData("2026-11", true)]
    [InlineData("2026-12", true)]
    [InlineData("2027-01", false)] // future
    [InlineData("2026-13", false)]
    [InlineData("2026-1", false)]
    [InlineData("11-2026", false)]
    [InlineData("", false)]
    public void Month_FormatAndNotFuture(string month, bool valid)
    {
        var validator = new MonthlyReportRequestValidator(new FakeTimeProvider(new DateTimeOffset(2026, 12, 13, 0, 0, 0, TimeSpan.Zero)));
        Assert.Equal(valid, validator.Validate(new MonthlyReportRequest(month)).IsValid);
    }
}
