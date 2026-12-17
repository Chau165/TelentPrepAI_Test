# Local Windows setup

This guide creates an independent developer environment. Use a local SQL Server catalog named with an `_Local`, `_Test`, `_Scratch`, or `_Disposable` suffix; never point a checkout at a populated production or review database.

## Requirements

- Windows 10/11, PowerShell 7, Git, .NET 8 SDK, compatible Node.js, Python 3.11, and LocalDB or a private local SQL Server instance.
- Initial Python dependency installation requires network access. Ollama is installed separately; bootstrap does not fetch binaries or models.
- API: 8080, Vite: 5173, DeepTutor: 8001. Provider service URLs are private operator configuration.

## Clone and bootstrap

```powershell
git clone https://github.com/Chau165/TelentPrepAI_Test.git
cd TelentPrepAI_Test
Copy-Item .env.example .env.local
notepad .env.local
.\scripts\doctor-local.ps1
.\scripts\bootstrap-local.ps1 -DryRun
.\scripts\bootstrap-local.ps1
```

Configure `.env.local` with a private local SQL Server database, approved service URLs, and your own provider credentials. Remote service URLs require HTTPS. Database connection targets must be local with an `_Local`, `_Test`, `_Scratch`, or `_Disposable` suffix. Do not commit or share this file. Development signing keys are stored outside the repository. `ACADEMIC_BOOTSTRAP_PASSWORD` and automatic manager bootstrap are disabled; provision roles and the first manager only through an approved process. The API never creates roles or runs SQL seed files. Without an approved baseline and provisioned account, the manager application cannot be started for authenticated use; local API-only development may explicitly set `Database__Required=false`.

The repository does not include the approved SQL Server baseline. A fresh database cannot be created from this checkout alone. The root Docker Compose files are historical PostgreSQL scaffolds and are not a supported deployment path for the current SQL Server Academic Manager. Do not run PostgreSQL migrations or seed files on SQL Server. Migration `003_academic_school_offerings.sql` is additive and requires the approved baseline plus an explicit migration plan. `Database__ApplyMigrations=false` by default.

## Configure and start

`bootstrap-local.ps1` restores .NET and frontend dependencies and creates an isolated Python venv under `.local/runtime`. It writes provider settings only under a new checkout-owned runtime home; existing external homes are preserved without changes. Ollama models are not downloaded unless explicitly requested. To install `nomic-embed-text`, first configure Ollama and then run:

```powershell
$env:OLLAMA_HOST = '127.0.0.1:11434' # Match Ollama__BaseUrl host and port.
ollama pull nomic-embed-text
```

Set `OLLAMA_MODELS` to reuse a model store. DeepTutor home and model data remain outside Git. Provider profiles and private credentials are configured in DeepTutor's local settings under `.local/runtime/deeptutor/home`; bootstrap never writes credentials into source files. Configure gateway URL and advertised model alias using private `NineRouter__BaseUrl` and `NineRouter__ComboModel` values.

```powershell
.\scripts\start-local.ps1
.\scripts\doctor-local.ps1
.\scripts\test-local.ps1
.\scripts\stop-local.ps1
```

Check API `/health` and `/ready`, DeepTutor knowledge/books health, Ollama's `nomic-embed-text` model and 768-dimension output, and the 9Router model alias. HTTP health alone does not validate a provider key. Optional read-only SQL smoke requires a separate empty LocalDB `_Test` catalog with `ApplicationIntent=ReadOnly`; CRUD smoke is destructive and needs explicit disposable-test approval.

## Troubleshooting

- Missing SDK: install .NET 8 SDK, not only the runtime.
- SQL readiness failure: verify an independent DB, least-privilege access, SQL Server availability and the connection string. Do not enable migrations blindly.
- Port conflict: inspect the listener; `stop-local.ps1` only stops processes recorded and verified as workspace-managed. It never stops shared SQL Server, 9Router, Ollama or DeepTutor processes.
- Missing embedding model: confirm `ollama list`; download only with authorization. Model changes require an index rebuild plan.
- DeepTutor 401/503: verify local settings and the provider without printing credentials.
- Indexing still running: check the existing job before retrying; do not submit duplicate jobs.

SQL Server, hosted 9Router, Ollama/model files, user accounts, Knowledge Bases and uploads are not recreated by `git clone`.
