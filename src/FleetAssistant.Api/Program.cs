using System.ClientModel;
using FleetAssistant.Api.AI;
using FleetAssistant.Api.Data;
using FleetAssistant.Api.Data.Seed;
using FleetAssistant.Api.Options;
using FleetAssistant.Api.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using OpenAI;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.Section));
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
builder.Services.Configure<RagOptions>(builder.Configuration.GetSection(RagOptions.Section));

var ai = builder.Configuration.GetSection(AiOptions.Section).Get<AiOptions>() ?? new AiOptions();
static bool Missing(string? v) => string.IsNullOrWhiteSpace(v) || v == "SET_VIA_SECRETS";
if (!EF.IsDesignTime)
{
    if (!ai.IsOllama && Missing(ai.ApiKey)) throw new InvalidOperationException("AI:ApiKey is not configured. Set it with dotnet user-secrets or the AI__ApiKey environment variable.");
    if (Missing(ai.ChatModel)) throw new InvalidOperationException("AI:ChatModel is not configured. Set it with dotnet user-secrets or the AI__ChatModel environment variable.");
    // Jwt:SigningKey becomes required in phase 2 when auth is added.
}

var connectionString = builder.Configuration.GetConnectionString("Fleet")
    ?? throw new InvalidOperationException("ConnectionStrings:Fleet is not configured.");
builder.Services.AddDbContext<FleetDbContext>(o => o.UseMySQL(connectionString));

builder.Services.AddSingleton(TimeProvider.System);
// OpenAI, or Ollama through its OpenAI-compatible endpoint (free, local; no API key needed).
builder.Services.AddChatClient(_ =>
    {
        var client = ai.IsOllama
            ? new OpenAIClient(new ApiKeyCredential("ollama"), new OpenAIClientOptions { Endpoint = new Uri(ai.Endpoint) })
            : new OpenAIClient(new ApiKeyCredential(ai.ApiKey));
        return client.GetChatClient(ai.ChatModel).AsIChatClient();
    })
    .UseFunctionInvocation()
    .UseLogging();
builder.Services.AddScoped<FleetTools>();
builder.Services.AddScoped<ChatService>();

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<FleetDbContext>();
    await db.Database.MigrateAsync();
    if (app.Environment.IsDevelopment()) await DataSeeder.SeedAsync(db);
}

app.MapControllers();
app.Run();

public partial class Program;
