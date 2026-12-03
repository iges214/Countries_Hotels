# Release build and validation report

This package is technically built and validated for MANUAL review/deployment. It is not a
claim that the entire test suite is green or that the unknown production database is ready.
Production history/schema, backups, private settings, actual delivery and live acceptance
checks remain required operator checkpoints. No hosted site/database/DNS operation was performed.

## Executed results

| Check | Result |
| --- | --- |
| React TypeScript/Vite production build | Passed; Vite 7.3.7 emitted its large-chunk advisory |
| ASP.NET Core Release publish | Passed; net10.0, framework-dependent, in-process IIS layout retained |
| Final full Release backend run | **137 passed, 17 failed, 154 total** |
| Verification/provider/recovery/session/model/SQL/maintenance subset | **54 passed, zero failed** |
| Modern booking-reliability suite | **6 passed** (request identity, ownership, reconciliation, concurrency, price review, cancellation) |
| Administrator suite | **10 passed** |
| Frontend Vitest | **18 passed** |
| Fixture browser run (admin, bookings, recovery, sessions, verification) | 53 passed initially; one assertion expected the obsolete verification placeholder |
| Corrected obsolete browser assertion | Targeted rerun passed; all 54 exercised cases passed across the run/rerun |
| Published application in Production mode on loopback | Passed: liveness, home, verify-email, reset-password, admin SPA routes; missing API stayed 404 |
| Published registration maintenance guard | Passed: HTTP 503 without a database connection or email key |
| Artifact structure/config scan | Passed: 311 payload files, API root + React wwwroot, correct HTTPS origin, registration closed |
| Forbidden files/secret-value scan | Passed: no private/development settings, local uploads, logs, DB files, source/test harness or PDBs; no known local secret value found in archive |
| Packaged versus tested assemblies | All five application assembly hashes match the tested Release outputs |

The frontend build uses a blank `VITE_API_URL` so API calls remain same-origin with
`https://igeshotel.online`. Server public defaults point verification and password reset links
to that origin. No real Resend key, SQL connection credential or JWT signing key is packaged.

The test host was tightened to default to an unconfigured fake sender and override real local
mail settings. An initial run was stopped after an older test inherited the newly configured
local sender instead of the intended unconfigured fixture (its address was reserved example
test data). The final run is isolated from real mail and uses synthetic users/databases. Do not
interpret these automated results as a new real production delivery test. You reported that
real verification delivery now succeeds locally; production still needs its own manual check.

## Existing failing tests

All 17 final failure names also occur in the previously tested untouched starting revision.
No new failing test names were introduced by this release preparation. Most older booking tests
omit the currently required request identifier or edit version; one attempts to deserialize an
error response's numeric status as a booking status string. Booking application code was not
changed to suppress these failures. Inspect `reports/backend-test-summary.json` for exact names.

These remain unresolved release limitations. Review their contracts and run the live/staging
booking acceptance checks before relying on this update; the passing modern reliability suite
does not justify claiming every historical booking scenario is proven. Earlier baseline evidence
remains at `output/email-verification/results/baseline.trx` in the shared development workspace.
The final raw result is `output/production-update-validation/release-final-backend.trx`.
Only sanitized summaries, not raw logs or secrets, are included in this release folder.

## SQL rehearsal

The new SQL Server cases used uniquely named local `NoNameHotel_EmailVerification_Tests_*`
databases, not the normal hotel database or production. The generated schema SQL was tested
from the complete BrowserSessionRenewal baseline through the latest migration. A forced later
DDL failure rolled back earlier DDL/history as intended. Re-executing the valid script was
idempotent, accounts/stamps remained unchanged, and the activation marker stayed inactive.

The offline activation script refused unset assertions and a wrong expected user count, then
confirmed synthetic legacy accounts while preserving credential/stamp/role markers. Repeating
it left a subsequently created account unconfirmed. The existing EF activation/registration
locking and guarded downgrade tests also passed. No production activation was executed.

## Release-preparation source changes

- `UserServices.cs`: optional `Registration:Enabled` maintenance guard, default true in existing
  source configurations. The public release JSON deliberately sets it false for safe cutover.
- `TestApplication.cs`: default fake mail and real-mail-secret overrides for isolated tests.
- `EmailVerificationTests.cs`: registration-maintenance coverage.
- `EmailVerificationSqlServerTests.cs`: guarded offline activation and atomic schema-script tests.
- `Frontend/tests/e2e/flows.spec.ts`: replace obsolete placeholder expectation with the real
  incomplete-verification-link state. No booking implementation or other frontend flow was rebuilt.
- `Publish-SmarterAsp.ps1`: reuse the original combined publish with `-PublicUpdate`, optional
  already-built frontend reuse, private/development exclusions, and checked staging-only cleanup.
- `ProductionUpdate.targets`, `Assemble-ProductionUpdate.ps1`, `Activate-EmailVerification-Offline.sql`:
  public artifact assembly and guarded SQL alternative. No automatic deployment/activation.
- Existing deployment documentation links to the new manual update guides. All pre-existing
  uncommitted authentication/frontend work was preserved; no push, commit, reset or stash was used.

## Reproduce locally

From `NoName_Hotel.sol`, use `scripts/Publish-SmarterAsp.ps1 -PublicUpdate`, then run
`scripts/Assemble-ProductionUpdate.ps1 -BuildDirectory <its-output-directory>` with a new release
directory. The final assembler adds public production logging and excludes debug symbols.
Never use the historical private-config copy to overwrite the current hosted settings.

Backend validation command, with LOCAL test opt-ins only:

```powershell
$env:IGES_VERIFICATION_SQL_TESTS='1'
$env:IGES_RELEASE_SCHEMA_SCRIPT='<absolute path to this release/database/02-schema-update-idempotent.sql>'
dotnet test NoName_Hotel.sol.sln --configuration Release
```

From `Frontend`: `npm test`, `npm run build`, then the Playwright verification/recovery/session/
admin/flows specs. The release manifest records versions, source state and per-file SHA-256 hashes.
