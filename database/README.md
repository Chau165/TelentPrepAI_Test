# SQL Server database

TalentPrep AI uses SQL Server as its authoritative application database. The
four EF Core modules map 60 business tables; a populated local database may also
contain system or migration-journal tables.

## Safe setup

1. Install LocalDB or a private local SQL Server instance and create an
   **empty, independent** database whose name ends in `_Local`, `_Test`,
   `_Scratch`, or `_Disposable`.
2. Configure a least-privilege Windows-authenticated connection in `.env.local`
   or `dotnet user-secrets` for `backend/src/TPAI.Api`. API startup refuses
   remote hosts and catalogs without one of the local/test-only suffixes.
3. Review `Database:ApplyMigrations` before starting the API. It defaults to
   `false`; the API never creates or resets a database automatically.
4. The checked-in `backend/migrations/sqlserver/003_academic_school_offerings.sql`
    is an additive, guarded migration for an approved SQL Server
   baseline only. The baseline DDL is **not included**. Do not run PostgreSQL
   files in `backend/migrations/` against SQL Server. Migration 003 is opt-in and
   must not target a database with unjournaled `schools` or
   `school_exam_offerings` tables.
5. Never target production, review, or another developer's populated database.
   The read-only catalog smoke and destructive CRUD smoke are separate opt-in
   checks; CRUD must use a disposable catalog explicitly named `Test`, `Scratch`,
   or `Disposable`.

## Schema evidence

Internal SQL Server catalog exports are not part of the public checkout. They
contain schema metadata, not rows, are not a baseline installation script, and
cannot provision a new database. The approved baseline and safe initial role
setup remain a separate prerequisite; no live database export, demo accounts,
or user hashes belong in this repository.
