# Design decisions

## Phase 1

- **Repository root.** The solution lives at the repository root rather than inside a `FleetAssistant/` folder; the layout below it follows spec section 3.
- **Package versions.** .NET 10 SDK; EF Core 10 (`MySql.EntityFrameworkCore` 10.0.12, `Microsoft.EntityFrameworkCore.Design` 10.x — 11.x requires net11); `Microsoft.Extensions.AI` / `.OpenAI` 11.1.0. API names used as in the spec: `AsIChatClient`, `GetResponseAsync`, `AIFunctionFactory.Create`, `AddChatClient(...).UseFunctionInvocation().UseLogging()`.
- **Swagger.** Swashbuckle is used for the Swagger UI the phase 1 acceptance check asks for. The template's `Microsoft.AspNetCore.OpenApi` was removed because its `Microsoft.OpenApi` 2.x dependency conflicts with Swashbuckle 11.
- **Tool date parameters are strings** (`yyyy-MM-dd`) parsed in C#, so a badly formatted date from the model produces a clear tool error instead of a binding failure. Ranges are inclusive days, implemented as `[from, to + 1 day)`.
- **Fuel efficiency** = km of trips *started* in the range ÷ litres of fuel entries *dated* in the range.
- **Tool errors** are returned to the model as `{ "error": "..." }` objects rather than thrown.
- **Phase 1 chat is stateless.** `POST /api/chat` answers a single question without saving it; conversations, history and auth come in phase 2 (conversations need a user). `conversationId` is echoed back.
- **Startup checks.** `AI:ApiKey` and `AI:ChatModel` must be set (the placeholder `SET_VIA_SECRETS` counts as missing). `Jwt:SigningKey` becomes required in phase 2.
- **Seed data** uses UTC dates relative to the day the seeder first runs, `Random(42)`, and makes vehicles at seed indexes 3, 11 and 17 roughly 35% less fuel-efficient. `GJ12AB1234` and `GJ01CD5678` are always present. The 20th vehicle is inactive and has no trips.
- **Ollama support.** `AI:Provider = "Ollama"` uses Ollama's OpenAI-compatible endpoint (`AI:Endpoint`, default `http://localhost:11434/v1`) through the same `Microsoft.Extensions.AI.OpenAI` client, so no extra package is needed and no API key is required. Use a tool-calling model (e.g. `qwen2.5:7b` or `llama3.1:8b`). On CPU-only machines answers can take 30 s or more, so raise `AI:RequestTimeoutSeconds` (e.g. 300).
- **Calendar periods in the system prompt.** The prompt adds the exact ranges for "this month", "last month", "this quarter" and "last quarter", computed in C#. Without them, the local model read "last month" as the last 30 days.
