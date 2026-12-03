# Production database checkpoint and SQL review

Production was not queried. Its actual history/schema/permissions remain a REQUIRED manual
checkpoint. Local migration state is irrelevant to the hosted database. The previous ZIP's
bundled SQL ended at `20261104175142_HomepageHeroCarousel`, but that does not prove it was applied.

Use SmarterASP **Databases → MSSQL → the existing database → Webconnect**, or connect SSMS to
the server/database shown in its connection settings using your existing credentials.
[Provider Webconnect instructions](https://www.smarterasp.net/support/kb/a2055/how-to-login-to-your-database-via-webconnect.aspx).
Choose the query/SQL execution area and confirm `SELECT DB_NAME()` before running anything else.
Do not select Create/Restore/Delete Database for this update.

`01-read-only-preflight.sql` displays the exact target, ordered `__EFMigrationsHistory`, aggregate
account/role/session/booking counts and activation state if present. Save it privately. Do not
export user password hashes, token values or full guest records into release reports.

## Supported schema update

The supplied `02-schema-update-idempotent.sql` is generated from EF Core for this range:

| Migration | Effect | Dependency/review |
| --- | --- | --- |
| `20261104175142_HomepageHeroCarousel` | Four non-null image URL fields on BranchWebsites, default empty | Applied conditionally if not already in history |
| `20261114100000_ExplicitDefaultBranch` | Hotel IsActive/IsDefaultBranch flags, constraint, filtered unique default-branch index | Defaults preserve active branches; no existing branch is arbitrarily designated default |
| `20261121140530_BookingRequestIdentity` | Nullable ClientRequestId/CreateRequestHash on Bookings; filtered unique index and consistency constraint | Existing bookings retain NULL request identity; no reservations are deleted or rewritten |
| `20261123154033_EmailVerificationInfrastructure` | New activation/throttle tables, seeded INACTIVE singleton | Reuses existing users/EmailConfirmed; does not confirm any account |

If history matches the previous ZIP through the carousel migration, only the final THREE run.
If it is exactly through `BrowserSessionRenewal`, all FOUR run. If all are already applied,
the script leaves schema/history unchanged. Missing/unknown/out-of-order histories stop before DDL.
Compare actual table columns/indexes with history too; idempotence does not repair schema drift.

The first eleven migrations, through `BrowserSessionRenewal`, must already be present. The
full older chain was inspected but is intentionally NOT blindly included: historical operations
include dropping the old Hotels.Rating column, changing string lengths/indexes, seeding roles,
and adjusting twin-room metadata with safeguards. An older production database needs its own
data review and tailored script rather than having these operations silently replayed.

The bounded update has no DROP TABLE/COLUMN, DELETE, TRUNCATE, role/password/security-stamp
update, user-ID rewrite, or booking data UPDATE. New constraints/indexes can still fail if the
physical schema/history is inconsistent. No payment table or payment provider is modified.
Only tables/entities in this project's migrations are covered; preserve any external payment data.

EF's guarded batches are dynamically compiled in sequence inside a SINGLE outer transaction;
the result is a single SQL batch without GO separators for query interfaces. On any error,
XACT_ABORT plus TRY/CATCH rolls back DDL/history changes. Do not split it, remove guards, mark
history manually, or execute later pieces after an error. The script does not issue USE, connect
to another server, or embed a connection credential. The expected DB/maintenance assertions
are deliberately unset in the delivered copy.

## Activation and postchecks

Only AFTER schema/files/settings are correct, while all account writers are stopped, manually
run `03-activate-email-verification-offline.sql` (or the existing CLI). Its expected DB, stopped-
writer assertion, expected user count, existing global-admin check, serializable transaction
and singleton update lock prevent an accidental broad backfill or repeat backfill.
Once active, subsequent registrations keep `EmailConfirmed=false`; repeating activation does
not change them. The local activation timestamp is not copied to production.

Run `04-post-deployment-checks.sql` afterward. Compare counts, IDs/roles/branch access and sample
bookings to preflight. All legacy users, including the admin, should be confirmed after first
activation, with passwords/stamps/sessions unchanged. Keep the activation record permanently;
the EF Down migration refuses to remove it after activation.
