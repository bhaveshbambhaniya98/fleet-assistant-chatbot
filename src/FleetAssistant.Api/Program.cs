using System.ClientModel;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Controllers;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Data.Seed;
using FleetAssistant.Api.Middleware;
using FleetAssistant.Api.Options;
using FleetAssistant.Api.Services;
using FleetAssistant.Api.Validators;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using OpenAI;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.Configure<AiOptions>(config.GetSection(AiOptions.Section));
builder.Services.Configure<JwtOptions>(config.GetSection(JwtOptions.Section));
builder.Services.Configure<RagOptions>(config.GetSection(RagOptions.Section));

var ai = config.GetSection(AiOptions.Section).Get<AiOptions>() ?? new AiOptions();
var jwt = config.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();

// Fail fast on missing configuration (skipped while dotnet-ef inspects the app).
static bool Missing(string? v) => string.IsNullOrWhiteSpace(v) || v == "SET_VIA_SECRETS";
if (!EF.IsDesignTime)
{
    if (!ai.IsOllama && Missing(ai.ApiKey))
        throw new InvalidOperationException("AI:ApiKey is not configured. Set it with dotnet user-secrets or the AI__ApiKey environment variable.");
    if (Missing(ai.ChatModel))
        throw new InvalidOperationException("AI:ChatModel is not configured. Set it with dotnet user-secrets or the AI__ChatModel environment variable.");
    if (Missing(ai.EmbeddingModel))
        throw new InvalidOperationException("AI:EmbeddingModel is not configured. Set it with dotnet user-secrets or the AI__EmbeddingModel environment variable.");
    if (Missing(jwt.SigningKey))
        throw new InvalidOperationException("Jwt:SigningKey is not configured. Set it with dotnet user-secrets or the Jwt__SigningKey environment variable.");
    if (jwt.SigningKey.Length < 32)
        throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");
}

var connectionString = config.GetConnectionString("Fleet")
    ?? throw new InvalidOperationException("ConnectionStrings:Fleet is not configured.");
builder.Services.AddDbContext<FleetDbContext>(o => o.UseMySQL(connectionString));

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpContextAccessor();

// OpenAI, or Ollama through its OpenAI-compatible endpoint (free, local; no API key needed).
// The client's own defaults (100 s network timeout, 3 automatic retries) would cut off slow local
// models and multiply waits; our services apply AI:RequestTimeoutSeconds / AI:ReportTimeoutSeconds and
// the single 429 retry the spec asks for.
OpenAIClient CreateOpenAIClient()
{
    var options = new OpenAIClientOptions
    {
        NetworkTimeout = TimeSpan.FromSeconds(Math.Max(ai.RequestTimeoutSeconds, ai.ReportTimeoutSeconds) + 30),
        RetryPolicy = new System.ClientModel.Primitives.ClientRetryPolicy(maxRetries: 0),
    };
    if (ai.IsOllama) options.Endpoint = new Uri(ai.Endpoint);
    return new OpenAIClient(new ApiKeyCredential(ai.IsOllama ? "ollama" : ai.ApiKey), options);
}

builder.Services.AddChatClient(_ => CreateOpenAIClient().GetChatClient(ai.ChatModel).AsIChatClient())
    .UseFunctionInvocation()
    .UseLogging();
builder.Services.AddEmbeddingGenerator(_ => CreateOpenAIClient().GetEmbeddingClient(ai.EmbeddingModel).AsIEmbeddingGenerator());
builder.Services.AddMemoryCache();

builder.Services.AddScoped<FleetTools>();
builder.Services.AddScoped<ICurrentUser, HttpCurrentUser>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ConversationService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<DocumentSourceCollector>();
builder.Services.AddScoped<DocumentTools>();
builder.Services.AddScoped<EmbeddingSearchService>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<ReportAgentService>();
builder.Services.AddValidatorsFromAssemblyContaining<ChatRequestValidator>();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = AuthService.SigningKey(string.IsNullOrEmpty(jwt.SigningKey) ? new string('x', 32) : jwt.SigningKey),
            NameClaimType = AuthService.NameClaim,
            RoleClaimType = AuthService.RoleClaim,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
// Every endpoint requires a valid JWT unless marked [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(ChatController.ConversationIdHeader, ChatController.SourcesHeader)));

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o =>
{
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token from POST /api/auth/login.",
    });
    o.AddSecurityRequirement(doc => new OpenApiSecurityRequirement
    {
        [new OpenApiSecuritySchemeReference("Bearer", doc)] = [],
    });
});

var app = builder.Build();

app.UseMiddleware<ExceptionHandlingMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
    await db.Database.MigrateAsync();
    // Seed in Development, or when Seed:Enabled is true (used by docker compose).
    if (app.Environment.IsDevelopment() || config.GetValue<bool>("Seed:Enabled")) await DataSeeder.SeedAsync(db);
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.Run();

public partial class Program;
