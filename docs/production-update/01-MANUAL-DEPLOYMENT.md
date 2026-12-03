# Manual SmarterASP update

## Verified layout and previous workflow

The earlier ZIP was found at `NoName_Hotel.sol/artifacts/smarterasp/20261112-181508/NoNameHotel-SmarterASP.zip`.
It contains published ASP.NET Core assemblies at root and the React build under `wwwroot`.
The original `scripts/Publish-SmarterAsp.ps1` builds React, publishes a framework-dependent
`net10.0` API, copies React into `wwwroot`, generates EF SQL and creates a root-level ZIP.
The earlier SQL includes history through `20261104175142_HomepageHeroCarousel`.

This update reuses that script with `-PublicUpdate` and the same in-process IIS hosting model.
Unlike the old ZIP, this one excludes development settings, local uploaded photos, logs and
the private production settings file. Published assemblies, runtime dependencies, public
settings, React assets and `web.config` are included. No separate frontend ZIP is needed.

Expected website directory after copying:

```text
<your EXISTING SmarterASP website root>/
  web.config                       # preserve/merge hosted customizations
  appsettings.json                 # public Release defaults
  appsettings.Production.json       # EXISTING private hosted file, preserved
  NoName_Hotel.api.dll
  NoName_Hotel.api.deps.json
  NoName_Hotel.api.runtimeconfig.json
  ... dependency DLLs ...
  app_offline.htm                   # temporary, only during maintenance
  wwwroot/
    index.html
    assets/
    uploads/                       # EXISTING hosted photos; never replace/delete
  <existing Data Protection keys>  # preserve wherever already stored
```

Use your hosting website details to identify its actual root. Do not guess a new path or
extract into an extra `publish`, release-name, or `wwwroot` directory. The existing API serves
both React and `/api/v1`; frontend fetches use the same origin. Production verification and
password-reset origins in the public defaults are `https://igeshotel.online`.

## Before maintenance

1. Read the build/test report; resolve or explicitly assess its outstanding booking-test cases.
2. Record a successful existing administrator login and an existing guest login. Record roles,
   branch access and a sample existing booking. Leave one logged-in browser tab for session checks.
3. Download a backup of current site files, private settings, `web.config`, uploads and key storage.
   Create/download a SQL backup as explained in `04-BACKUP-ROLLBACK.md`.
4. Open the EXISTING database in Webconnect or SSMS. Run `database/01-read-only-preflight.sql`.
   Save its output privately and confirm the database name, history, counts and administrator membership.
   The local database name/count is NOT evidence of the production name/count.
5. Compare history with `03-DATABASE-REVIEW.md`. If too old, unknown, missing IDs, or physical
   schema differs from history, STOP and obtain a migration review. Do not mark migrations applied manually.
6. Follow `02-CONFIGURATION-CHECKLIST.md`: set Production environment, private Resend key and
   domain/URL settings; preserve current JWT/connection/key-ring settings. Set
   `Registration__Enabled=false`. Use the correct application pool only.
7. Inspect the ZIP contents and release manifest. Compare its generated `web.config` with the
   hosted one. If the hosted file holds secrets/custom handlers/settings, preserve it and merge
   only necessary hosting changes; both files use `dotnet .\NoName_Hotel.api.dll`, in-process.

## Maintenance, SQL and upload

1. Upload `maintenance/app_offline.htm` as **`app_offline.htm` in the existing WEBSITE ROOT**.
   Confirm browsing the public site returns that maintenance page and requests have drained.
   ASP.NET Core Module shuts down the app while this file exists. Stop other instances,
   background account creators, imports and direct account writers as well. A frontend banner
   or the new registration switch cannot stop an older binary from registering accounts.
2. Take a final database backup after draining requests. Keep maintenance in place throughout
   schema work, file replacement, and activation. Do not execute production operations on the local DB.
3. In the production database query interface, open a COPY of
   `database/02-schema-update-idempotent.sql`. Set its exact `@ExpectedDatabase` and change
   `@AllAccountWritersStopped` to `1` only after completing the stop/drain checks. Execute the
   ENTIRE single-batch script. It is derived from EF's idempotent SQL and wraps all changes in
   one transaction. On ANY error, stop; do not continue to activation or ignore failed statements.
4. Rerun preflight/check history. The latest ID must be
   `20261123154033_EmailVerificationInfrastructure`, with the supporting tables present.
   The activation timestamp should remain NULL if verification was never activated here before.
5. In SmarterASP **Files**, upload `NoNameHotel-SmarterASP-Update.zip`. Use **Unzip** and choose
   the existing website root. If the extractor cannot safely preserve the customized hosted
   `web.config`, extract into a temporary non-public sibling folder and copy the published files
   to root while keeping the hosted configuration. Do not delete/recreate the whole website directory.
6. Replace released DLLs, dependency/runtime files, public `appsettings.json`, React `wwwroot/index.html`
   and `wwwroot/assets` files. Preserve private `appsettings.Production.json`, uploaded photos,
   key storage and `app_offline.htm`. Old hashed assets may remain until later housekeeping;
   no directory cleanup is necessary for this update. Do not upload guides, SQL, reports, local
   database files, test harnesses, local environment files or source code into the public site.
7. Confirm `Registration__Enabled=false` remains in the application-pool environment. Environment
   variables override JSON. Confirm no hosted setting overrides either frontend URL with localhost.

SmarterASP's documented ZIP operation is **Files → select ZIP → Unzip → destination**.
[Provider instructions](https://www.smarterasp.net/support/kb/a2414/how-to-extract-a-zip-file-in-file-manager.aspx).
For the maintenance mechanism see [Microsoft app_offline documentation](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/app-offline?view=aspnetcore-10.0).

## One-time legacy activation — while still offline

If production already has a non-null activation timestamp, do not reset it or backfill again.
The activation operation safely returns without changing users when already active.

If your plan has an operator shell, from the existing site root with its normal Production
configuration, the existing utility is:

```powershell
dotnet .\NoName_Hotel.api.dll --activate-email-verification --confirm-registration-stopped --expected-database YOUR_ACTUAL_PRODUCTION_DATABASE_NAME
```

This command requires the correct private connection configuration and configured sender/origin.
Do not run `dotnet ef database update` blindly against an unreviewed hosted connection.

If shared hosting has no shell, use **the supplied SQL alternative** in Webconnect/SSMS:

1. Run preflight again with all writers stopped; note the current total users and admin membership.
2. Open a COPY of `database/03-activate-email-verification-offline.sql`.
3. Set the exact expected database name, expected existing-user count and maintenance assertion.
4. Execute the WHOLE single-batch script. It takes the same singleton `UPDLOCK, HOLDLOCK` as
   updated registration inside a serializable transaction. It updates only legacy `EmailConfirmed`
   values and the activation marker/count. It changes no credential, role, session or booking data.
5. Run `database/04-post-deployment-checks.sql`. Confirm the marker, legacy count and administrator
   confirmations. Before first reopening, there should be zero unconfirmed legacy users.
   An unexpected user count or missing administrator stops activation rather than guessing.

No public activation endpoint is introduced. Do not edit the activation row or issue a blanket
user confirmation UPDATE outside this guarded procedure. Local activation does not activate production.

## Validate, then reopen registration

1. With SQL/config/files verified, remove ONLY the temporary root `app_offline.htm`. Do not remove
   private configuration or key files. The next request starts the app; use Pool Manager restart/recycle
   if your control panel requires it after environment changes. Keep `Registration__Enabled=false`.
2. Check `/health/live`, `/health/ready`, homepage, room/branch listings, uploaded photos and SPA
   routes such as `/verify-email`. An invalid/incomplete verification URL must not claim success.
3. Sign in with the existing administrator and guest passwords. Confirm administrator branch
   permissions, existing bookings and the browser tab/session left open before maintenance, within
   normal expiry limits. Deployment must not rotate credentials or force password resets.
4. Confirm an attempted new registration is temporarily unavailable while the setting is false.
5. When these checks pass, set `Registration__Enabled=true` and recycle/restart the correct pool
   if needed. This opens public registration too. For private acceptance testing, first use an
   available hosting IP restriction or a separate staging site/database; no secret registration bypass
   is included. Do not mistake the frontend's visible form for the backend accepting registrations.
6. Immediately create a new account with an inbox YOU control. It must remain unconfirmed, show
   check-inbox, and fail login with confirmation-required. Confirm email arrival and that the link
   starts `https://igeshotel.online/verify-email#...`. Opening it alone must not confirm; select
   **Verify email**, then sign in successfully. Keep the test account for your later manual review.
7. Test resend and password recovery with an account you control. A reset changes passwords only
   when the reset form is completed; use a dedicated test account if preserving its password matters.
8. Check existing booking creation/edit/cancellation with approved test data, rates and branch
   access. Compare existing data counts and sample records to preflight. Do not create real guest
   reservations or promise payments/refunds just to exercise a deployment check.
9. Review server logs and the Resend dashboard for acceptance, delivery, bounces, errors and quota.
   If new-mail delivery fails, close registration again (`Registration__Enabled=false`) while repairing.
   Do not disable verification, mark the new account confirmed manually, or reactivate the legacy backfill.
