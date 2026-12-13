using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Services;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FleetAssistant.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(AuthService auth, ICurrentUser currentUser, IValidator<LoginRequest> validator) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<LoginResponse> Login(LoginRequest request, CancellationToken ct)
    {
        await validator.ValidateOrThrowAsync(request, ct);
        return await auth.LoginAsync(request, ct);
    }

    [HttpGet("me")]
    public Task<UserDto> Me(CancellationToken ct) => auth.GetUserAsync(currentUser.Id, ct);
}
