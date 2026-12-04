# Backend and SQL tests

Run `dotnet restore NoName_Hotel.sol.sln`, `dotnet build NoName_Hotel.sol.sln --configuration Release --no-restore`, and `dotnet test NoName_Hotel.sol.sln --configuration Release --no-build --no-restore` from the backend repository root. `global.json` selects the SDK.

Every SQL case is part of the complete suite. No SQL opt-in flags, external release folders, production credentials, or application connection strings are used. The guarded SQL assets under `NoName_Hotel.Tests/Fixtures/Sql` are copied to the test output. They preserve the reviewed release guards and account/data preservation assertions. Missing files, missing prerequisites, and an incorrect SQL rejection fail tests.

On Windows without SQL test settings, fresh LocalDB databases are used. On Ubuntu, start a dedicated SQL Server 2022 Developer container bound to loopback and configure:

| Variable | Value |
| --- | --- |
| `IGES_TEST_SQL_HOST` | `127.0.0.1` (only loopback host names/addresses are accepted) |
| `IGES_TEST_SQL_PORT` | Container's published TCP port, e.g. `14333` |
| `IGES_TEST_SQL_PASSWORD` | A generated password for this disposable container's `sa` account |

The workflow pins the validated SQL Server 2022 CU28 Linux image by digest and creates and masks a fresh password for each run; no GitHub secret needs to be provisioned. Do not print the password or a connection string. SQL readiness is checked before testing, all tests run, TRX results are retained on failure, and the container is removed afterward. Push and pull request triggers are preserved. Review and revalidate the image digest when applying future SQL Server container updates.

The test connection factory generates a unique `IGES_Tests_<uuid>` database for each fixture and rejects connections it did not issue. Never forward a production server onto the test port. These tests apply existing migrations only to their own new databases. Tests intentionally leave local databases available for review; deleting a disposable container deletes only the test databases inside it.

Fixtures include guarded authentication preflight/migration/postflight scripts from the reviewed 2026-12-01 release and the earlier email-verification schema/activation scripts. The authentication target database is replaced with a test-only placeholder. Production deployment scripts and migration files are not changed. Update these test assets deliberately when the corresponding release scripts change; do not remove guards or assert only that some exception occurred.

The existing migration-history assertion verifies sixteen migrations and no pending model changes. A test/CI correction requires no new migration or production database change.
