# Fleet Assistant

An AI chat assistant for transport operations: staff ask questions in plain English about vehicles, trips and diesel use, and about company policy documents. Answers come from the MySQL fleet data (through read-only C# tools the model can call) and from uploaded documents (retrieval-augmented generation), and stream into a React chat UI.

> Work in progress: the full README (screenshots, architecture, design notes) comes in the final phase. See `docs/DECISIONS.md` for every design choice so far.

## Run with Docker

Requirements: Docker, and [Ollama](https://ollama.com) on the host with the two models pulled:

```
ollama pull qwen2.5:7b
ollama pull nomic-embed-text
```

Then:

```
cp .env.example .env      # fill in passwords and JWT_SIGNING_KEY
docker compose up --build
```

Open http://localhost:3000. The API is on http://localhost:8080.

To use OpenAI instead of Ollama, set the OpenAI lines in `.env` (provider, key, models and the RAG settings shown there).

On a CPU-only machine a local model takes roughly 20-60 seconds per answer.

## Run locally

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
dotnet run
```

The API applies migrations and loads demo data on start in Development. Then in `web/fleet-assistant-ui`: `npm install` and `npm run dev`, and open http://localhost:5173.

## Demo logins (development only)

| Email | Password | Role |
| --- | --- | --- |
| admin@fleet.local | Password@123 | Admin (can upload, view, download and delete documents) |
| employee@fleet.local | Password@123 | Employee |

Sample documents to upload are in `docs/samples/`.

## Notes

- AI tools are read-only and the model never writes SQL; every query is C# with EF Core.
- Document embeddings are stored in MySQL and searched in memory, which suits a small number of documents. At larger scale a vector database (Qdrant, Azure AI Search, or MySQL HeatWave vector features) would replace this.
