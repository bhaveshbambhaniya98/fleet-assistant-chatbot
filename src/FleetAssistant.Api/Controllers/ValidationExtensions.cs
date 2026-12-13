using FluentValidation;

namespace FleetAssistant.Api.Controllers;

public static class ValidationExtensions
{
    /// <summary>Throws FluentValidation's ValidationException, which the middleware turns into a 400.</summary>
    public static async Task ValidateOrThrowAsync<T>(this IValidator<T> validator, T instance, CancellationToken ct)
    {
        var result = await validator.ValidateAsync(instance, ct);
        if (!result.IsValid) throw new ValidationException(result.Errors);
    }
}
