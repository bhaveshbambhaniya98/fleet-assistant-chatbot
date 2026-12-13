using System.Security.Claims;
using System.Text;
using FleetAssistant.Api.Dtos;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Entities;
using FleetAssistant.Api.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace FleetAssistant.Api.Services;

public class AuthService(FleetDbContext db, IOptions<JwtOptions> jwtOptions, TimeProvider time)
{
    public const string UserIdClaim = "sub";
    public const string RoleClaim = "role";
    public const string NameClaim = "name";

    private static readonly PasswordHasher<User> Hasher = new();

    public static SymmetricSecurityKey SigningKey(string key) => new(Encoding.UTF8.GetBytes(key));

    public async Task<LoginResponse> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email, ct);
        // Same error for unknown email and wrong password, so accounts can't be discovered.
        if (user is null || Hasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
            throw new AuthenticationFailedException("Invalid email or password.");

        var opts = jwtOptions.Value;
        var expires = time.GetUtcNow().UtcDateTime.AddMinutes(opts.ExpiryMinutes);
        var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = opts.Issuer,
            Audience = opts.Audience,
            Expires = expires,
            Subject = new ClaimsIdentity(
            [
                new Claim(UserIdClaim, user.Id.ToString()),
                new Claim(NameClaim, user.Name),
                new Claim("email", user.Email),
                new Claim(RoleClaim, user.Role),
            ]),
            SigningCredentials = new SigningCredentials(SigningKey(opts.SigningKey), SecurityAlgorithms.HmacSha256),
        });
        return new LoginResponse(token, expires, ToDto(user));
    }

    public async Task<UserDto> GetUserAsync(int userId, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new AuthenticationFailedException("User no longer exists.");
        return ToDto(user);
    }

    private static UserDto ToDto(User u) => new(u.Id, u.Name, u.Email, u.Role);
}
