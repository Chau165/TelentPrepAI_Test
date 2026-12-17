# Main Flow 1 local development

Use the independent setup in `docs/setup/windows-local.md`. This note documents the local flow without naming or loading the owner's SQL Server database, demo accounts, secret files, or runtime paths.

## Start

```powershell
Copy-Item .env.example .env.local
# Configure a private SQL Server database and credentials in .env.local.
.\scripts\doctor-local.ps1
.\scripts\bootstrap-local.ps1
.\scripts\start-local.ps1
```

The API requires a database connection by default. `Database__ApplyMigrations=false` remains the default. Do not use the historical PostgreSQL seed or a populated review database. The SQL Server baseline is not included, so a fresh database requires an approved schema baseline from the database owner.

The UI runs on port 5173 with the API on port 8080. DeepTutor and embedding/LLM providers run as separately configured services. Provider URLs and keys stay in local server configuration, never source or browser state.

## Regression tests

```powershell
.\scripts\test-local.ps1
```

The default suite performs no database CRUD. SQL read-only smoke requires a dedicated empty LocalDB `_Test` catalog in `TPAI_TEST_SQLSERVER_READONLY_CONNECTION_STRING` with `ApplicationIntent=ReadOnly`; it checks the catalog and generates EF model SQL without reading business tables. CRUD smoke is destructive and requires an explicitly disposable database whose name ends in `_Test`; never target production, review, or personal data.

## Stop

```powershell
.\scripts\stop-local.ps1
```

The stop script only terminates verified processes launched and recorded by this checkout. It does not stop shared SQL Server, Ollama, 9Router, or DeepTutor runtime processes.
