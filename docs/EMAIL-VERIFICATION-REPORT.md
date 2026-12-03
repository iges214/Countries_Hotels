# Email verification implementation report — 23 November 2026

## Outcome and boundaries

Implemented locally with the existing ASP.NET Core 10 Identity, SQL Server/EF Core 10.0.15,
JWT access tokens, rotating refresh-cookie sessions, roles, password recovery, and React 19
application. No authentication-provider replacement or Google login was introduced.

The domain is **igeshotel.online**. `igeshotel.com` is explicitly rejected by the default
sending-domain check and appears only as a documented mismatch/negative test. Resend uses the
existing `IHotelMailSender` abstraction; SMTP remains its default selectable transport.
No production NuGet package or frontend dependency was added.

No production database, DNS, hosting settings, API keys or deployed service was connected to
or modified during implementation. Existing `NoName_HotelDb` and its accounts were not modified.
No existing test account was deleted. The implementation remains uncommitted for review.

The starting repositories were at backend `5633a65081f70557cf7c5171931247914d526637` and frontend
`ca6579a63287ee9ae1a032152d84b0b70a208d10`. Their working trees were clean when this approved
implementation began; previously audited work was already present in those revisions. No reset,
stash, checkout, or replacement of that work was performed. Baseline testing used a separate
archive of the starting backend revision under `output/email-verification/baseline`.

## Existing functionality preserved

Registration keeps DTO and Identity validation, password hashing, unique-email enforcement,
and assignment to the ordinary `User` role. Login keeps password checks and five-attempt/
15-minute lockout. Access token signing keys/issuer/audience/schemes and cookie settings are
unchanged. Security-stamp checks, refresh rotation, inactivity/max lifetimes, password-reset
revocation, global administrator roles and branch assignments remain in use.

Identity's `EmailConfirmed` field and token providers already existed; email confirmation,
resend, enforcement, and real React verification screens did not. Password recovery and an
injectable SMTP mail sender already existed and were extended rather than duplicated.

## Implemented behavior

- A seeded, inactive database singleton records the one-time activation boundary.
- Activation locks the same row as registration and confirms all accounts already present.
  It changes only `EmailConfirmed` on those users and records the boundary/count. IDs, roles,
  branch assignments, hashes, security/concurrency stamps, bookings, and sessions are preserved.
- Repeated activation never backfills again. The operator command checks the expected database
  and an explicit maintenance assertion. A migration downgrade refuses to remove an active boundary.
- Post-activation registration creates a pending user and requests a branded HTML/text email.
  Role-assignment failure rolls back only that new registration rather than deleting an account.
  Provider failures leave pending accounts available for a later resend.
- Identity confirmation tokens have a dedicated configurable lifetime (24 hours by default),
  user/purpose/stamp validation and tamper protection. Tokens are not stored in plaintext.
- Fragment links keep credentials out of normal URL/referrer logs. Loading a page never confirms
  an account. An explicit POST does so; successful confirmation offers login without issuing a session.
- Custom login, session creation/renewal and stamped-JWT validation enforce confirmation after
  activation. Wrong credentials retain generic errors; only a correct password exposes the
  confirmation-required login message. Legacy unstamped JWT compatibility remains unchanged.
- Public resend/recovery responses are neutral. Verification sends share a 60-second cooldown
  and five-attempt/hour account allowance; password recovery has a separate allowance.
- All real mail transports share durable 90/day, 2500/month and one-second interval budgets,
  including administrator replies. Failures consume budget conservatively. Quota scopes do
  not disturb pending changes in the caller's unit of work.
- Resend uses a fixed HTTPS API endpoint, DI, backend secret configuration, cancellation,
  bounded timeout/response parsing, redirects disabled, sanitized failures and no automatic retry.
  Logs describe submission acceptance, never assert recipient delivery, and do not contain tokens,
  bodies, API keys or provider error bodies.
- React reuses existing verification routes, typography, buttons, errors, loading and return-route
  validation; adds `/check-email`; and explains confirmation-required login without rebuilding forms.

## Database and migration review

Added `20261123154033_EmailVerificationInfrastructure`, its designer and model snapshot update.
It creates only `EmailVerificationStates` and `AccountEmailThrottles` and seeds inactive state.
It does not activate enforcement, backfill users, or change the users table schema.

Reviewed and left unchanged the earlier pending migrations: `HomepageHeroCarousel`,
`ExplicitDefaultBranch`, and `BookingRequestIdentity`. The audit found the existing local
database at `BrowserSessionRenewal`; production migration history was not inspected.
No migration was applied to the existing local hotel database.

Tests used isolated SQLite and uniquely named `NoNameHotel_EmailVerification_Tests_<random>`
LocalDB databases. The SQL tests applied migrations only to their new databases, tested locking
and guarded rollback, and left those test databases for manual review rather than deleting them.
The browser harness used an in-memory database and fake captured email, and was stopped afterward.

## Executed checks and results

| Check | Result |
| --- | --- |
| Backend solution build | Final explicit build passed with zero warnings/errors |
| Final backend full suite, including opted-in SQL Server tests | **134 passed, 17 failed, 151 total** |
| Verification/provider/recovery/session/model subset within final run | **51 passed, zero failed** |
| Untouched starting backend full suite | **104 passed, 18 failed, 122 total** |
| Comparison of final failures with starting revision | All 17 final failures already occur in the baseline; no new failing test names |
| Migration-history/model assertion | Updated for the new migration; now passes (the baseline expected 13 while source already contained 14) |
| Frontend production build | Passed; Vite emitted its existing large-chunk advisory |
| Frontend unit tests | **18 passed** |
| Verification/recovery/session/admin fixture browser run | **42 passed, one initial-loading timeout** |
| Rerun of the timed-out administrator case | **Passed** in isolation |
| Real-controller browser registration → inbox → blocked login → explicit confirmation → successful login | **Passed**; no automatic confirmation POST on page load |
| Operator status / repeated activation on isolated SQL test database | Passed; repeated activation retained one legacy confirmation and one pending new user |
| Wrong-database and missing-maintenance-flag command tests | Correctly refused with nonzero exits |
| Desktop/mobile verification screenshots | Rendered and visually inspected; existing site styling retained |

Initial sandbox-only build/test attempts hit process/temporary-file restrictions and were rerun
with local process access. The frontend harness initially selected machine-default .NET 11 and
failed static-assets compilation; `Frontend/global.json` now pins the same .NET 10 SDK as the
backend, and the harness rebuilt and ran successfully. These environmental failures are not
reported as passing attempts.

The remaining failures are in existing booking tests. Most reach the current booking validation
with older request payloads; one tries to deserialize an error's numeric `status` as a booking
string. No booking implementation was changed to hide these failures. The full suite is **not green**.
The failing baseline cases span `ApiRegressionTests` (2), `GuestAccountTests` (1), `RoomLayoutTests`
(2), `IgesHotelTests` (6), and `InactiveBranchTests` (6), including the three route variants of
`New_bookings_cannot_bypass_branch_deactivation`.

Detailed evidence is in `output/email-verification/results/final-backend.trx`, `baseline.trx`,
`email-verification.trx` and `verification-and-sql.trx`, relative to the shared workspace root.
Screenshots are under `output/email-verification/screens/`.

Administrator coverage includes real password login before/after activation, preservation of
ID/hash/security stamp/concurrency stamp/role, continued use of the pre-activation JWT and refresh
cookie, admin endpoint access, and repeated activation leaving a later account unconfirmed.
SQL Server coverage includes a held registration transaction blocking activation, correct legacy
inclusion, post-boundary enforcement, concurrency-safe account throttling, and blocked downgrade.

## Full source/document file list

Paths below are relative to their respective repository roots. No old migration was edited.

Backend modified:

- `NoName_Hotel.Application/Contracts/AuthContracts/IUserServices.cs`
- `NoName_Hotel.Application/Contracts/IHotelMailSender.cs`
- `NoName_Hotel.Application/DTO/AuthDto/AccountDtos.cs`
- `NoName_Hotel.Application/DTO/AuthDto/RegisteredUserDto.cs`
- `NoName_Hotel.Application/Services/AuthServices/BrowserSessionService.cs`
- `NoName_Hotel.Application/Services/AuthServices/UserServices.cs`
- `NoName_Hotel.Common/Constants/ErrorCodes.cs`
- `NoName_Hotel.Infrastructure/Data/NoName_hotel_DbContext.cs`
- `NoName_Hotel.Infrastructure/Migrations/NoName_hotel_DbContextModelSnapshot.cs`
- `NoName_Hotel.Infrastructure/Storage/HotelMailSender.cs`
- `NoName_Hotel.Tests/ModelAndAvailabilityTests.cs`
- `NoName_Hotel.api/Controllers/Auth/AuthController.cs`
- `NoName_Hotel.api/Controllers/BaseApiController.cs`
- `NoName_Hotel.api/Program.cs`
- `NoName_Hotel.api/RateLimiting/ApiRateLimiting.cs`
- `NoName_Hotel.api/appsettings.Development.json`
- `NoName_Hotel.api/appsettings.json`
- `docs/IGES.md`
- `docs/SMARTERASP-DEPLOYMENT.md`
- `docs/appsettings.SmarterAsp.example.json`

Backend created:

- `NoName_Hotel.Application/Contracts/AuthContracts/IEmailVerificationStore.cs`
- `NoName_Hotel.Application/Services/AuthServices/EmailVerificationOptions.cs`
- `NoName_Hotel.Application/Services/AuthServices/EmailVerificationService.cs`
- `NoName_Hotel.Application/Services/AuthServices/EmailVerificationTemplate.cs`
- `NoName_Hotel.Domain/Entities/Models/EmailVerificationState.cs`
- `NoName_Hotel.Infrastructure/Repositories/EmailVerificationStore.cs`
- `NoName_Hotel.Infrastructure/Storage/ResendMailClient.cs`
- `NoName_Hotel.Infrastructure/Migrations/20261123154033_EmailVerificationInfrastructure.cs`
- `NoName_Hotel.Infrastructure/Migrations/20261123154033_EmailVerificationInfrastructure.Designer.cs`
- `NoName_Hotel.Tests/EmailVerificationTests.cs`
- `NoName_Hotel.Tests/EmailVerificationSqlServerTests.cs`
- `NoName_Hotel.Tests/ResendMailClientTests.cs`
- `docs/EMAIL-VERIFICATION.md`
- `docs/EMAIL-VERIFICATION-REPORT.md`

Frontend modified:

- `README.md`
- `ADMIN.md`
- `src/App.tsx`
- `src/api.ts`
- `src/pages/Auth.tsx`
- `tests/ApiHarness/Program.cs`

Frontend created:

- `global.json`
- `src/pages/EmailVerification.tsx`
- `tests/e2e/verification.spec.ts`
- `tests/e2e/verification-backend.spec.ts`

## Remaining manual work

Follow [EMAIL-VERIFICATION.md](EMAIL-VERIFICATION.md) for exact configuration keys, local commands,
DNS/Resend instructions, test commands, migration review, production sequence and rollback.
Set up a separate local scratch database and your own development key when you want to test
real inbox delivery. Automated tests require neither a real key nor a verified Resend domain.

You must manually add/verify `igeshotel.online` in Resend, copy its exact generated DNS records
into the authoritative DNS zone, create restricted sending keys, and configure backend secrets.
No generated DNS values or verification success was invented. Current public nameservers matched
SmarterASP; its DNS manager, rather than a guessed registrar dashboard, is documented.

Before any production rollout: review the 17 existing booking test failures, inspect actual
production migration history and administrator access, back up the database, confirm the mail
budget against the provider account, verify actual delivery, and preserve existing JWT settings
and applicable Data Protection keys. Rehearse on staging. Perform the documented stop/drain,
schema deployment, compatible-code deployment and one-time activation only after separate approval.
Do not downgrade to a binary that ignores verification after activation.
