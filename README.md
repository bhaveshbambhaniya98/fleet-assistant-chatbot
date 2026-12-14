# Fleet Assistant

An AI chat assistant for transport operations: staff ask plain-English questions about vehicles, trips, diesel use and company policy documents, and get answers from the fleet database and uploaded documents.

![Chat page](docs/screenshots/chat.png)

<!-- Demo GIF placeholder: record a short run-through, save it as docs/screenshots/demo.gif and add: ![Demo](docs/screenshots/demo.gif) -->

## Features

- **Chat over fleet data.** The model answers from MySQL through read-only C# tools (fuel usage, top consumers, trips, fuel efficiency, efficiency ranking, month-on-month comparison, vehicle list). It never writes SQL.
- **Answers stream in** token by token, and follow-ups ("and the month before?") use the conversation history.
- **Documents (RAG).** Admins upload PDF or text policies; they are chunked, embedded and searched, and answers name their source document. Questions the documents don't cover get "not found in the documents".
- **Monthly report agent.** An Admin picks a month; an agent built with Microsoft Agent Framework writes a report with a top-consumers table, month-on-month change and flagged vehicles. It stays *Pending approval* until an Admin approves or rejects it; approved reports are then visible to every user.
- **Accounts and roles.** JWT login; Employees chat, see their own history and read approved reports; Admins also manage documents and generate and review reports.
- **Runs on OpenAI or locally on Ollama**, with one setting.

| Documents | Reports |
| --- | --- |
| ![Documents page](docs/screenshots/documents.png) | ![Reports page](docs/screenshots/reports.png) |

## Architecture

```
 ┌──────────────┐  HTTPS + JWT  ┌──────────────────────────────────────────────┐
 │ React (Vite) │ ────────────► │ ASP.NET Core API (.NET 10)                   │
 │  chat, docs, │ ◄──────────── │  Controllers → Services → EF Core DbContext  │
 │  reports     │  streamed text│                                              │
 └──────────────┘               │  ChatService ──► IChatClient ──────────────────► OpenAI / Ollama
                                │      │  (function calling)                   │
                                │      ├──► FleetTools (read-only) ──┐         │
                                │      └──► SearchDocuments ─────────┤         │
                                │  ReportAgentService (Agent Framework)        │
                                │      └──► FleetTools               │         │
                                └────────────────────────────────────┼─────────┘
                                                                     ▼
                                                            ┌────────────────┐
                                                            │    MySQL 8     │
                                                            │ fleet data,    │
                                                            │ chats, docs,   │
                                                            │ embeddings,    │
                                                            │ reports        │
                                                            └────────────────┘
```

## Tech stack

| Layer | Technology |
| --- | --- |
| Backend | .NET 10, ASP.NET Core Web API (controllers) |
| Data | EF Core 10 with `MySql.EntityFrameworkCore`, MySQL 8 |
| AI | `Microsoft.Extensions.AI` (`IChatClient`, `IEmbeddingGenerator`) + `Microsoft.Extensions.AI.OpenAI` |
| Agent | Microsoft Agent Framework (`Microsoft.Agents.AI`) |
| Auth / validation | JWT bearer, `PasswordHasher<T>`, FluentValidation |
| PDF text | PdfPig |
| Frontend | React 19, TypeScript, Vite, React Router, Tailwind CSS |
| Tests | xUnit, Moq, EF Core in-memory |
| Containers | Docker, docker compose, nginx |

## How to run

### With Docker

Requirements: Docker, and [Ollama](https://ollama.com) on the host with the two models pulled (or an OpenAI key, see below):

```
ollama pull qwen2.5:7b
ollama pull nomic-embed-text
```

Then:

```
cp .env.example .env      # fill in passwords and JWT_SIGNING_KEY
docker compose up --build
```

Open http://localhost:3000. The API is on http://localhost:8080. Migrations and demo data are applied on start.

To use OpenAI instead of Ollama, fill in the OpenAI lines in `.env` (provider, key, models and the RAG settings shown there). On a CPU-only machine a local model takes roughly 20–60 seconds per answer, and the monthly report agent needs `OLLAMA_CONTEXT_LENGTH=8192`.

### Locally

Requirements: .NET 10 SDK, Node 20+, MySQL 8, and Ollama or an OpenAI key.

From `src/FleetAssistant.Api`, set user secrets (values are never committed):

```
dotnet user-secrets set "ConnectionStrings:Fleet" "server=localhost;port=3306;database=fleet_assistant;user=fleet;password=..."
dotnet user-secrets set "Jwt:SigningKey" "<at least 32 random characters>"
dotnet user-secrets set "AI:Provider" "Ollama"
dotnet user-secrets set "AI:ChatModel" "qwen2.5:7b"
dotnet user-secrets set "AI:EmbeddingModel" "nomic-embed-text"
dotnet user-secrets set "AI:RequestTimeoutSeconds" "300"
dotnet user-secrets set "Rag:MinSimilarity" "0.6"
dotnet user-secrets set "Rag:QueryPrefix" "search_query: "
dotnet user-secrets set "Rag:DocumentPrefix" "search_document: "
dotnet ef database update
dotnet run
```

For OpenAI set `AI:Provider` to `OpenAI`, `AI:ApiKey`, the two model names, and leave the `Rag` settings at their defaults. In Development the API also applies migrations and loads demo data on start; Swagger is at `/swagger`.

Then in `web/fleet-assistant-ui`:

```
npm install
npm run dev
```

and open http://localhost:5173. Run the tests with `dotnet test` from the repository root.

## Demo logins (development only)

| Email | Password | Role |
| --- | --- | --- |
| admin@fleet.local | Password@123 | Admin (documents and reports) |
| employee@fleet.local | Password@123 | Employee (chat, approved reports) |

Sample documents to upload are in `docs/samples/` (`fuel-policy.pdf`, `driver-rules.txt`).

## Example questions

- Which 5 trucks used the most diesel last month?
- What was the fuel efficiency of GJ12AB1234 last month?
- How many trips did GJ12AB1234 make from Ahmedabad to Mumbai this quarter?
- How much diesel did GJ01CD5678 use last month? …and the month before?
- What does the fuel policy say about non-approved pumps? *(after uploading the sample)*
- What is the leave policy? *(answers "not found in the documents")*

## Design decisions

The full list, with the reasons, is in [`docs/DECISIONS.md`](docs/DECISIONS.md). In short:

- **Read-only tools.** Every AI tool is a C# method that only reads; the AI cannot insert, update or delete anything.
- **The model never writes SQL.** Queries are written in C# with EF Core. The model only picks a tool and its arguments, which are validated (dates, vehicle numbers) before use. Calculations such as month-on-month change are done in C#, so the model copies numbers rather than computing them.
- **Embeddings in MySQL.** Chunk vectors are stored as JSON, cached in memory and compared in C#. That is fine for a few dozen documents; at larger scale a vector database (Qdrant, Azure AI Search, or MySQL HeatWave vector features) would replace it.
- **Human approval for agent output.** Reports are saved as *Pending approval* and only an Admin can approve or reject them; a report can be reviewed once. Employees see only approved reports, so approval is what publishes a report.
- **Secrets.** API keys, the JWT signing key and database passwords come only from user secrets or environment variables (`.env`, git-ignored). Committed config holds `SET_VIA_SECRETS` placeholders, and the API refuses to start if a required secret is missing.

## Limitations and next steps

- Vector search is in-memory over all chunks; it won't scale to large document sets.
- Small local models are slow on CPU and less reliable at tool calling than hosted models; prompts and tools were shaped around `qwen2.5:7b`.
- The JWT is kept in `sessionStorage`; an httpOnly cookie with CSRF protection would be safer.
- No refresh tokens or user management UI; users come from the seeder.
- The same Admin can generate and approve a report; a rule that a different person must review it would need more than one Admin.
- Reports are plain markdown; export to PDF or Excel would be a natural next step.
- No rate limiting per user, and no tracing or metrics beyond logs.
