using System.Security.Claims;

namespace FleetAssistant.Api.Services;

public interface ICurrentUser
{
    int Id { get; }
}

public class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public int Id =>
        int.TryParse(accessor.HttpContext?.User.FindFirstValue(AuthService.UserIdClaim), out var id)
            ? id
            : throw new AuthenticationFailedException("Not authenticated.");
}
