using System.Globalization;
using FleetAssistant.Api.Dtos;
using FluentValidation;

namespace FleetAssistant.Api.Validators;

public class ChatRequestValidator : AbstractValidator<ChatRequest>
{
    public const int MaxLength = 2000;

    public ChatRequestValidator()
    {
        RuleFor(x => (x.Message ?? "").Trim())
            .NotEmpty().WithMessage("Message is required.")
            .MaximumLength(MaxLength).WithMessage($"Message must be at most {MaxLength} characters.")
            .OverridePropertyName("message");
    }
}

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(150);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
    }
}

public class MonthlyReportRequestValidator : AbstractValidator<MonthlyReportRequest>
{
    public MonthlyReportRequestValidator(TimeProvider time)
    {
        RuleFor(x => x.Month)
            .NotEmpty().WithMessage("Month is required.")
            .Must(m => DateTime.TryParseExact(m, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            .WithMessage("Month must be in YYYY-MM format.")
            .Must(m => !DateTime.TryParseExact(m, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                       || d <= new DateTime(time.GetUtcNow().Year, time.GetUtcNow().Month, 1))
            .WithMessage("Month cannot be in the future.");
    }
}
