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

## Phase 2

- **Auth.** JWT bearer with HMAC-SHA256; claims `sub`, `name`, `email`, `role` (`MapInboundClaims = false`). A fallback authorization policy makes every endpoint require a token unless it is `[AllowAnonymous]` (only login). `Jwt:SigningKey` must be at least 32 characters. Passwords use ASP.NET Core `PasswordHasher<T>`. Unknown email and wrong password return the same 401.
- **Validation.** FluentValidation validators are called explicitly from controllers (`ValidateOrThrowAsync`); the automatic ASP.NET integration package is deprecated. Failures become 400 `ValidationProblemDetails`. The monthly-report validator exists already so its tests could be written in this phase.
- **Errors.** One middleware maps exceptions to RFC 7807: validation → 400, auth → 401, not found / not owner → 404, AI failure → 503, anything else → 500 (exception text only in Development).
- **History replays tool calls (schema addition).** `Messages` has an extra nullable `ToolCalls` longtext column: a JSON array of the tool calls and results behind each assistant answer (results over 8,000 characters are replaced by a note). Prompts send the last `AI:MaxHistoryMessages` messages, and before each earlier assistant answer they replay its tool call and tool result messages. Without this, `qwen2.5:7b` answered every follow-up ("and the month before?") without calling a tool and invented the figures. With it, 3 of 3 runs called `GetFuelUsage` for the right month. Ollama ignores `tool_choice: "required"`, so forcing a tool call was not an option, and a reminder in the prompt did not help.
- **Follow-up prompt rule.** The system prompt also tells the model to recompute the period for follow-ups and gives the range for "the month before last month".
- **Streaming.** The 429 retry is only possible before the first chunk is sent. If the AI fails after streaming has started, the response simply ends (the status code is already sent) and nothing is saved; the client reloads messages. On client disconnect the partial answer is saved with " [interrupted]".
- **Frontend.** React 19 + Vite 8 + Tailwind 4 (the scaffold's current versions; the spec asks for React 18+). `@tailwindcss/typography` is used for markdown styling; it is a Tailwind plugin, not a component library. The conversation is kept in component state rather than the URL.
- **JWT storage.** The token is kept in memory and `sessionStorage`. This survives a page reload but not closing the tab, and is readable by any script on the page, so an XSS bug could steal it. An httpOnly cookie would hide it from scripts but needs CSRF protection and same-site deployment; for this project the simpler header-based approach was chosen. On any 401 the client clears the token and goes to /login.

## Phase 3

- **PDF package.** The official PdfPig package on NuGet is `PdfPig` (namespace `UglyToad.PdfPig`), version 0.1.16. The `UglyToad.PdfPig` package ID on NuGet is an unofficial "custom" prerelease build and is not used. Text is extracted with `ContentOrderTextExtractor`.
- **Embeddings.** `IEmbeddingGenerator` comes from the same OpenAI client as chat, so it works with OpenAI or with Ollama's OpenAI-compatible endpoint. With Ollama the model is `nomic-embed-text`, which expects `search_query: ` / `search_document: ` prefixes; these are configurable as `Rag:QueryPrefix` and `Rag:DocumentPrefix` (empty by default).
- **Similarity threshold.** `nomic-embed-text` scores unrelated text much higher than OpenAI models do. Measured against the samples: relevant questions scored 0.63-0.80 and unrelated ones ("leave policy", "salary", "dress code") up to 0.53. `Rag:MinSimilarity` stays 0.3 in `appsettings.json` (spec default, suits OpenAI) and is set to 0.6 for Ollama (user secrets locally, `docker-compose.yml` default).
- **Vector search.** Chunk embeddings are stored as JSON in MySQL, all cached in `IMemoryCache`, and compared in C#; the cache is cleared on upload and delete. A vector database (Qdrant, Azure AI Search, MySQL HeatWave vectors) would replace this at larger scale.
- **Sources.** A scoped `DocumentSourceCollector` records the document names `SearchDocuments` returned during a request; they are saved in `Messages.Sources` and returned in the body and `X-Sources` header of `POST /api/chat`.
- **Viewing and downloading documents (addition to the spec).** `Documents` has an extra nullable `Content` longblob column holding the original upload, served by `GET /api/documents/{id}/file` (Admin; `?download=true` for an attachment, otherwise inline). The stored content type comes from the validated extension (`application/pdf` or `text/plain; charset=utf-8`), never from the browser, and responses send `X-Content-Type-Options: nosniff`, so an uploaded file cannot be served back as HTML. Documents uploaded before this change have no stored file and return 404 with a message to upload them again. The page fetches the file with the bearer token and opens it from a blob URL, because a plain link cannot send the token.
- **Upload limits.** Validator checks extension (.pdf/.txt), size (1 byte-10 MB) and name length; the service rejects files with no extractable text. An unreadable PDF is a 400, an embeddings failure a 503.
- **Samples.** `docs/samples/fuel-policy.pdf` (rendered from text with PdfPig, so the demo exercises PDF extraction) and `docs/samples/driver-rules.txt`. Each is under 600 words, so each becomes one chunk.
- **Docker.** The API image runs as the .NET images' non-root `app` user; the web image uses `nginx-unprivileged`. Compose seeds demo data by setting `Seed__Enabled=true` (seeding otherwise runs only in Development), so Swagger and Development error details stay off in the containers. The MySQL healthcheck pings over TCP, because on first start MySQL runs a temporary setup server reachable only through the socket; the API also has `restart: on-failure`. By default the containers use Ollama on the host through `host.docker.internal`; Ollama itself is not containerised because its models are several GB and it is much faster with host hardware.

## Phase 4 – Monthly report agent

- **Microsoft Agent Framework: `Microsoft.Agents.AI` 1.29.0.** The agent is built with
  `IChatClient.AsAIAgent(new ChatClientAgentOptions { Name, Description, ChatOptions = { Instructions, Tools }, UseProvidedChatClientAsIs = true })`
  and run with `AIAgent.RunAsync(string, cancellationToken:)`, which returns an `AgentResponse` (`.Text`, `.Messages`, `.Usage`).
  `ChatClientAgentOptions` has no `Instructions` property; instructions go in `ChatOptions.Instructions`.
  `UseProvidedChatClientAsIs = true` stops the agent from adding its own function-invocation layer, because the
  registered `IChatClient` already has `UseFunctionInvocation()` and logging.
- **New read-only tool `CompareFuelUsage`.** The spec's steps 1–2 call `GetTopFuelConsumers` twice and leave the
  model to match vehicles and compute the month-on-month change. With qwen2.5:7b that produced invented
  previous-month figures in testing. The new tool does the matching, the percentage (one decimal, `null` when
  there was no fuel last month) and the >20% flag reason in C#, so the model only copies numbers. It is an EF Core
  query like the other tools and writes nothing.
- **`GetFleetEfficiencyRanking` takes an optional `count`** (default 50, as before), so the agent asks for the
  worst 3 directly. Ties are broken by vehicle number so results are stable.
- **The report prompt** follows the spec's five steps but names the exact tools and date ranges (computed in C#
  from the requested month), and asks for the table columns explicitly.
- **Approval:** a generated report is saved as `PendingApproval`. Approve/Reject is allowed only from
  `PendingApproval`; a second review returns **409 Conflict** (new `ConflictException`). Rejected reports are kept.
- **Timeouts:** `AI:ReportTimeoutSeconds` (default 600) applies to report generation. The OpenAI client's own
  100-second network timeout and its 3 automatic retries are switched off in `Program.cs`, so our timeouts and
  the single 429 retry from Phase 2 are the only ones that apply. Before this, a slow local model was cut off
  after 100 s and retried 3 times.
- **Ollama context:** the report needs about 4,000 input tokens, which is at Ollama's default context limit of
  4,096. Set `OLLAMA_CONTEXT_LENGTH=8192` for Ollama. On a CPU-only laptop a report takes about 5–8 minutes.

## Phase 5 – Polish

- **README** follows spec section 14. Screenshots were captured from the Docker app (Ollama, qwen2.5:7b) with a headless browser. The demo GIF is still a placeholder comment in the README; record it and save it as `docs/screenshots/demo.gif`.
- **Build warnings.** `dotnet build` and `npm run build` finish with no warnings; the two nullable warnings in `ChatServiceTests` were fixed.
- **Secrets check.** The full Git history was searched for API keys, signing keys and passwords; only placeholders (`SET_VIA_SECRETS`, `change-me`) and `${...}` references to `.env` were found. `.env` has never been committed.
- **Deviations from the spec, summarised:** solution at the repository root and `FleetAssistant.slnx` (the .NET 10 default) instead of `.sln`; Ollama supported as an alternative provider; React 19 instead of 18; `PdfPig` package ID; extra `Messages.ToolCalls` and `Documents.Content` columns; extra `CompareFuelUsage` tool and `count` on `GetFleetEfficiencyRanking`; document view/download endpoint. Reasons are in the phase sections above.
- **Employees can read approved reports (change to the spec).** The spec makes `/reports` Admin-only, which left approval with no effect. Now `GET /api/reports` returns every report to Admins and only `Approved` reports to everyone else, and `/reports` is open to all logged-in users with the month picker, Generate and Approve/Reject shown only to Admins. Generating, approving and rejecting stay Admin-only in the API.
