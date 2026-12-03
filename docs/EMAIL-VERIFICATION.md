# Email verification: local setup and controlled activation

Implemented for the existing ASP.NET Core 10 Identity/JWT application and React 19 website.
The sending domain is **igeshotel.online**, and the intended sender is
`IGES Hotel and Suites <no-reply@igeshotel.online>`. `igeshotel.com` is a different
domain and must not be substituted. No pre-existing `.com` sender configuration was found
in the audited source. A negative test deliberately uses `.com` to detect this mistake.

Nothing in application startup or the EF migration activates verification or backfills users.
No production migration, activation, deployment, DNS edit, real email, or secret change was
performed for this implementation. Existing local hotel/test accounts were left untouched.

## What changes for guests

Before activation, registration/login behave as before. At activation, all existing users
are marked confirmed, including global and branch administrators. New manual registrations
after that transaction commits start with `EmailConfirmed = false` and receive a verification
email. Registration returns no JWT or refresh cookie. React displays `/check-email`.

The link opens `/verify-email#userId=...&token=...`. The fragment keeps credentials out of
ordinary HTTP URL and referrer logs. Opening the page does not confirm anything: the guest
must select **Verify email**, which sends a POST. Success offers sign-in without automatically
creating a session. Invalid/expired/incomplete links offer `/resend-verification`.
`/verification-expired` remains a usable recovery route. A correct-password login for an
unconfirmed account returns HTTP 403 with `code: email_confirmation_required`; wrong-password
responses and lockout rules are preserved.

Identity generates and validates confirmation tokens, including purpose, user, security stamp,
tampering and expiration. A separate configuration of Identity's Data Protection token provider
sets confirmation expiry to 24 hours by default; password-reset token lifetime is unchanged.
There is no plaintext token column. Reconfirming a still-valid token is idempotent, issues no
session, and does not mutate the account again. Resending does not invalidate earlier links;
all valid links become harmless after confirmation and eventually expire.

## Configuration

No production NuGet dependency was added. Resend uses the documented HTTPS API via a typed
`HttpClient`. Existing SMTP configuration remains the default. All secrets belong on the
backend. Keep `VITE_API_URL` empty to use the existing same-origin development proxy.

| Configuration key | Production environment variable | Default / purpose |
| --- | --- | --- |
| `HotelMail:Provider` | `HotelMail__Provider` | `Smtp`; choose `Resend` to use its API |
| `Resend:ApiKey` | `Resend__ApiKey` | Secret; no source default |
| `Resend:SendingDomain` | `Resend__SendingDomain` | `igeshotel.online` |
| `Resend:From` | `Resend__From` | `IGES Hotel and Suites <no-reply@igeshotel.online>` |
| `EmailVerification:FrontendUrl` | `EmailVerification__FrontendUrl` | Development: `http://127.0.0.1:5173`; production: `https://igeshotel.online` |
| `EmailVerification:TokenLifetimeHours` | `EmailVerification__TokenLifetimeHours` | 24; supported range 1–168 |
| `EmailVerification:ResendCooldownSeconds` | `EmailVerification__ResendCooldownSeconds` | 60; supported range 30–3600 |
| `EmailVerification:MaxEmailsPerHour` | `EmailVerification__MaxEmailsPerHour` | 5; supported range 1–10 |
| `HotelMail:Limits:DailyLimit` | `HotelMail__Limits__DailyLimit` | 90 attempts per UTC day |
| `HotelMail:Limits:MonthlyLimit` | `HotelMail__Limits__MonthlyLimit` | 2500 attempts per UTC calendar month |
| `HotelMail:Limits:MinimumIntervalSeconds` | `HotelMail__Limits__MinimumIntervalSeconds` | At least 1 second between application submissions |
| `DataProtection:KeysPath` | `DataProtection__KeysPath` | Optional persistent, access-controlled key directory |
| `PasswordReset:FrontendUrl` | `PasswordReset__FrontendUrl` | Existing password-reset configuration; keep working value |

Resend sender configuration checks that `From` matches `SendingDomain`. Frontend origin must
be an absolute HTTPS origin without credentials/path/query/fragment; HTTP is allowed only
for loopback development. Request headers and caller-supplied return URLs never form email links.
React retains its existing restricted return-route allowlist.

Local User Secrets are outside the repository but are not an encrypted vault. From the solution
directory, configure a **separate development key** yourself:

```powershell
dotnet user-secrets set "HotelMail:Provider" "Resend" --project .\NoName_Hotel.api
dotnet user-secrets set "Resend:ApiKey" "<your-development-key>" --project .\NoName_Hotel.api
dotnet user-secrets set "EmailVerification:FrontendUrl" "http://127.0.0.1:5173" --project .\NoName_Hotel.api
```

Do not paste a key into chat, source, React variables, screenshots, or a shared command history.
Use the hosting provider's secret/environment configuration for production later. No real key
was requested, installed, or used during automated testing.

## Local database and execution

Use a separate disposable database, never the existing `NoName_HotelDb` or a production copy
that contains active accounts. The following commands are instructions, not automatically run
against your existing database:

```powershell
# From NoName_Hotel.sol; explicitly overrides any inherited connection configuration.
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ConnectionStrings__NoName_HotelDbConnectionString = 'Server=(localdb)\MSSQLLocalDB;Database=NoNameHotel_EmailVerification_Local;Integrated Security=True;TrustServerCertificate=True'
dotnet ef migrations script --idempotent --project .\NoName_Hotel.Infrastructure --startup-project .\NoName_Hotel.api --output .\artifacts\review-local-migrations.sql
# Review the SQL and the target before running:
dotnet ef database update --project .\NoName_Hotel.Infrastructure --startup-project .\NoName_Hotel.api
dotnet run --project .\NoName_Hotel.api --launch-profile http
```

In a second terminal under `Frontend`, run `npm ci`, then `npm run dev`, and open
`http://127.0.0.1:5173`. Configure an appropriate local JWT key using the existing User Secrets
setup. Never replace the deployed key when updating production.

For a real local Resend smoke test, verify the sending domain and configure your development
key first. Real inbox arrival, spam filtering, DNS verification and provider quota availability
cannot be proven by the fake sender. Register an account before local activation if you want
to exercise legacy compatibility, then run the explicit command below against ONLY this scratch
database. After activation, register a different new account, verify it, and sign in. Existing
test accounts are not deleted by these commands.

## Activation and migration safety

`20261123154033_EmailVerificationInfrastructure` creates `EmailVerificationStates` and
`AccountEmailThrottles`, and inserts a single inactive state row. It changes no existing users.
The pre-existing `AspNetUsers.EmailConfirmed` field is reused. The model snapshot was updated;
older migrations were not rewritten.

The audited local database lagged source at `BrowserSessionRenewal`. Review these older pending
migrations separately: `HomepageHeroCarousel` (four image fields), `ExplicitDefaultBranch`
(branch flags/constraints/index), and `BookingRequestIdentity` (request identity fields/index/
constraint). Production migration history was not read and must be checked separately later.

Read status (read-only, but connects to the explicitly configured target):

```powershell
dotnet run --project .\NoName_Hotel.api --no-launch-profile -- --email-verification-status
```

Activation is an operator command, never an HTTP endpoint:

```powershell
# EXAMPLE FOR THE SCRATCH DATABASE ONLY. Stop every account writer first.
dotnet run --project .\NoName_Hotel.api --no-launch-profile -- --activate-email-verification --confirm-registration-stopped --expected-database NoNameHotel_EmailVerification_Local
```

The command checks the expected database name and sender/frontend configuration. The stop flag
is an operator assertion, not a mechanism that shuts down remote servers. Verify that every old
application instance, background account writer, import and registration request is stopped.
Configuration checks do not prove the API key is valid or the domain is verified; manually test
delivery before activation.

Both updated registration and activation acquire the same SQL Server `UPDLOCK, HOLDLOCK` in a
serializable transaction. A registration that commits first is included in the legacy backfill;
one that runs afterward requires verification. The transaction updates only `EmailConfirmed`
for unconfirmed existing accounts and permanently records activation. Repeating it checks the
marker first and never backfills again. Missing state/schema fails rather than silently disabling
the policy. There is no configuration switch that can turn off an active boundary.

Legacy IDs, password hashes, roles, branch assignments, security/concurrency stamps, bookings,
and browser-session records remain unchanged. Normal session expiry/lockout/revocation still
applies. Old JWT compatibility is retained. The migration's `Down` operation refuses to remove
the activation table once active; do not manually delete or reset that row.

## Abuse controls and delivery behavior

Authentication and verification endpoints have IP limits. Verification resends and registration
email share a durable per-account cooldown/hourly allowance; password recovery has its own
allowance. Unknown accounts do not create throttle rows. Public resend and recovery responses
do not expose account state, cooldown, configuration, or provider submission outcome.

`IHotelMailSender` reserves a shared SQL-backed budget for **all** real outgoing messages,
including recovery and administrator replies, across application instances and SMTP/Resend.
Reservations occur in independent database scopes so callers' tracked updates are preserved.
Failures and uncertain submissions still consume budget; there are no automatic retries or
provider fallback. Rapid concurrent requests may be suppressed and can be requested again
later. A provider failure after account creation leaves a pending account, not a deleted account.

Resend's documented Free plan currently allows 100/day and 3000/month. The default application
budgets leave headroom. They cannot account for other apps, dashboard sends, or inbound emails
sharing your Resend account; inspect the provider dashboard and lower budgets as necessary.
UTC day/calendar-month counters are application guardrails, not a mirror of provider billing.
Monitor exhaustion and failures and adjust for a paid plan only deliberately.

Resend submission has a 15-second bound, request cancellation, a fixed HTTPS endpoint,
redirects disabled, bounded receipt parsing, and no automatic retry. Provider error bodies and
message content are never logged. A successful API receipt means **accepted**, not delivered.
Existing administrator `Sent` status retains its documented submission meaning. Delivery/bounce
monitoring is available in Resend; a signed webhook integration is not included here.

## Manual Resend and DNS setup

1. Open Resend **Domains → Add Domain**, enter `igeshotel.online`, select a region, and enable
   sending. Do not add `igeshotel.com` or enable inbound receiving just for verification mail.
2. Open the domain's **Records** tab. Copy the exact record types, names, values, TTLs and MX
   priorities supplied for YOUR account. No generated DNS values are embedded in this repository.
3. Public NS lookup during the audit returned `ns1.site4now.net`, `ns2.site4now.net`, and
   `ns3.site4now.net`. These match SmarterASP. In its member account, use **Domains → DNS Records
   → DNS Manager** for this domain. The registrar may differ from the DNS host.
4. Add Resend's DKIM and SPF/return-path configuration: depending on the dashboard, these may be
   TXT/MX or CNAME records. Use the actual types shown. Ensure the panel does not append the
   domain twice to record names. CNAME records should be DNS-only, not proxied.
5. Inspect existing records at each exact hostname first. Do not add multiple SPF policies at
   the same name, replace working mailbox MX records, or put a CNAME alongside other record
   types at the same hostname. Resend's sending return-path MX is distinct from receiving mail
   for the root domain. Keep the website's A/AAAA/CNAME records unchanged.
6. In Resend select **Verify DNS Records** and wait for successful sending verification. If
   pending, compare public records with dashboard values. No verification success is claimed here.
7. Review DMARC with existing mail senders. Disable open/click tracking for authentication links.
8. Open **API Keys → Create API Key**, choose **Sending access**, restrict it to `igeshotel.online`,
   and store it securely when displayed. Use separate development/production keys.
9. Configure the backend sender and key above. `From` is not a mailbox-creation operation.

Official references: [Resend domains](https://resend.com/docs/add-a-domain),
[API keys](https://resend.com/docs/create-an-api-key),
[HTTP send API](https://resend.com/docs/api-reference/emails/send-email),
[limits](https://resend.com/pricing),
[submission versus delivery](https://resend.com/docs/webhooks/event-types),
[SmarterASP DNS records](https://www.smarterasp.net/support/kb/a2028/how-to-edit-domain-dns-records-directly-from-your-account.aspx).

## Automated tests

From `NoName_Hotel.sol`:

```powershell
dotnet build .\NoName_Hotel.sol.sln
dotnet test .\NoName_Hotel.sol.sln
# Explicit opt-in: creates a uniquely named LOCAL test database; never uses a supplied SQL connection.
$env:IGES_VERIFICATION_SQL_TESTS = '1'
dotnet test .\NoName_Hotel.Tests --filter 'FullyQualifiedName~EmailVerification|FullyQualifiedName~ResendMailClient|FullyQualifiedName~PasswordRecovery|FullyQualifiedName~BrowserSession|FullyQualifiedName~Infrastructure_preserves_migration_history'
```

SQLite tests use isolated databases, captured fake mail and ephemeral Data Protection. The SQL
test hardcodes LocalDB, creates `NoNameHotel_EmailVerification_Tests_<random>`, applies migrations
there, checks concurrent registration/activation, repeated activation and concurrent quotas, and
leaves the new test database for manual review. It never connects to the hotel database.

From `Frontend`, run `npm test`, `npm run build`, and the fixture browser tests:

```powershell
npm run test:e2e -- tests/e2e/verification.spec.ts tests/e2e/recovery.spec.ts tests/e2e/session.spec.ts tests/e2e/admin.spec.ts
```

For a complete real-controller browser test, start the loopback-only fake-mail harness in its
own terminal and keep it running:

```powershell
$env:IGES_EMAIL_VERIFICATION_TESTS = '1'
dotnet run --project tests/ApiHarness/ApiHarness.csproj
```

In another frontend terminal:

```powershell
$env:IGES_EMAIL_VERIFICATION_TESTS = '1'
npm run test:e2e -- tests/e2e/verification-backend.spec.ts
```

The test harness captures verification links at `/harness/verification-link` only in the isolated
test process. It is not part of the published API and must not be deployed. Stop it after testing.
For existing recovery/backend browser suites, start the harness without verification mode to
retain their pre-activation fixture behavior.

## Later production sequence and rollback

Production operations require separate authorization. Before cutover, back up the database,
record migration history, validate actual administrator access/role assignments, and inventory
current JWT settings and Data Protection keys. Preserve the signing key, issuer, audience,
authentication schemes, cookie settings and existing application discriminator. If configuring
`KeysPath`, preserve/migrate applicable existing keys with appropriate permissions and encryption;
an empty replacement key ring can invalidate outstanding reset links. Windows persistence uses
DPAPI for the service identity; multi-instance hosting needs a suitable shared/protected key ring.

Verify Resend/DNS and smoke-test real delivery separately. Rehearse the reviewed SQL and activation
on staging first. Deploy the additive schema before new code serves traffic. During the final
window, stop/drain all instances and registration writers, deploy the compatible frontend/backend,
activate once against the explicitly named database, and restart. Verify an existing administrator
login, an existing access/refresh session, role/branch permissions and existing guest bookings.
Then check a new account is blocked, receives mail, confirms only after POST, and can sign in.
Monitor resend quotas, provider failures, HTTP errors and delivery/bounce outcomes.

Before activation, additive schema may remain while reverting code. After activation, do NOT
roll back to an old binary that ignores `EmailConfirmed`: it would admit unverified new accounts.
Keep the verification-aware backend and boundary, temporarily close registration/resends if
needed, and repair the provider/UI. Do not globally re-confirm users, rotate keys, drop tables,
delete accounts or restore an old database over newer bookings as a routine rollback.
