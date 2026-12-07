# Phase 1: reservation and financial foundation

Historical implementation record. The portfolio migration retires the journal, obligation, allocation, refund, penalty, stored card, policy versioning and work-queue tables. It refuses to retire tables containing data. Guest verification, test payment evidence, branch permissions and audit history remain.


This is a dormant backend foundation. It does not enable guest checkout, Paystack HTTP,
payment pages, card charging, financial controllers, expiry jobs, notifications or later-phase
reservation workflows. No gateway implementation or financial worker is registered.

## Phase 1A: required payment reservation lifecycle

Payment-enabled bookings must have a non-null, defined `ReservationLifecycle`: AwaitingPayment
(1), Reserved (2), Cancelled (3), Expired (4), or NoShow (5). The persistence guard applies this
invariant on insert and update without assigning a default. The pure inventory evaluator also
rejects missing/undefined payment lifecycles instead of treating them as available inventory.
The transition graph, hold boundary, existing ownership/hold rules and legacy inventory behavior
remain unchanged. Legacy bookings continue to require account ownership and a null lifecycle.

The additive migration `20261207095034_RequirePaymentReservationLifecycle` replaces only
`CK_Bookings_WorkflowOwner`. The payment branch now explicitly uses `Lifecycle IS NOT NULL`
and the enum's supported values; SQL Server CHECK constraints accept UNKNOWN, so the previous
`BETWEEN 1 AND 5` alone did not reject null. The 17 previous migration implementations/designers
are retained unchanged. The snapshot was regenerated with EF Core tooling.

Before changing the constraint, a transaction-protected preflight checks payment-enabled rows
for null/unsupported lifecycles. SQL error 51303 requires explicit remediation if any exist.
There is no backfill, deletion, reclassification or automatic choice of lifecycle. Review the
actual reservation evidence before planning any remediation; do not substitute a blanket default.
The correction does not activate payment-enabled booking workflows or authorize production
migration execution. Reverting this corrective migration alone restores the original weaker
constraint and must not be treated as an invariant-preserving rollback.

Phase 1A validation covered all 306 discovered backend cases in disk-safe batches: 306 passed,
zero failed/skipped. This includes 43 new lifecycle cases (34 domain/persistence, nine SQL),
and 34 real SQL integration/release cases overall, using isolated Windows SQL Server LocalDB.
EF reports no pending model changes. Frontend source remains unchanged; its 27 unit tests,
production build and six relevant guest/admin/booking-contract browser checks passed. The final
browser run reused the previously built, hash-verified isolated harness after disk exhaustion;
no test assertions or permanent runner configuration were changed. NuGet vulnerability-data
retrieval was unavailable (NU1900); the existing frontend bundle-size warning remains. Evidence
and forward SQL are outside both repositories in `../output/phase1a-lifecycle-20261207`.

## Compatibility boundary

`Booking.Workflow` defaults to `Legacy` in C# and SQL. The existing creation endpoint continues
to create legacy bookings. Existing Pending/Confirmed/Cancelled values and DTOs are unchanged.
Confirmed is not interpreted as paid. There is no payment, acceptance, receipt or age backfill.

Legacy bookings retain the existing availability and check-in/out behavior, including capacity
protection for bookings without physical room assignments. Nullable age/item-date fields mean
unknown, not zero. `BookingRoom.ItemId` is a technical stable identifier; the composite primary
key `(BookingId, RoomId)` remains in place. SQL generates technical identities for old rows.

The new lifecycle and pure hold evaluator are independent of the old BookingStatus. A future
payment-enabled reservation is refused by ordinary legacy edit, confirm/cancel and check-in/out
mutations until the coordinated workflows are implemented. No current client can set the new
marker through the existing booking DTOs. Existing catalogue availability queries deliberately
retain their old semantics in Phase 1. The activation phase must update all inventory queries
together; manually inserting payment-enabled bookings is not a supported activation mechanism.

## Policies and occupancy

The four existing RoomCategory values remain unchanged. Twin resolves to Normal/Standard.
Platinum takes precedence over Honeymoon. The approved templates are in
`NoName_Hotel.Domain/Finance/ReservationPolicy.cs`: 50% minimum payment; 90/92.5/95/100%
eligible refunds; 24/24/12/6-hour refund windows; 48/36/24/12-hour rescheduling windows;
1/2/3/unlimited free date reschedules. VVIP and Platinum permit guarantees, with 20/10%
late-cancellation and 40/25% no-show assessments, less applicable paid credit.

Children are below 18, including infants. The policy representation disallows children and
requires accounts for premium categories, and disallows public Platinum booking. Full route
and booking-level enforcement is Phase 2, not partially activated here. The existing Platinum
backend behavior identified in Phase 0 is therefore a Phase 2 blocker, not a new capability.

Published policy versions have stable category keys, increasing version numbers, effective
dates and publication metadata. New versions supersede earlier effective versions; published
rows cannot be updated/deleted through EF or SQL DML. Global publication primitives require
a system Administrator and an explicit publication permission. There is no publication UI/API.
Approved templates are not automatically inserted as historical publications or acceptance.

Item snapshots preserve policy JSON, category/designations, rate, currency, accepted terms/demo
versions, acceptance time, original dates and predecessor/version relationships. Snapshots are
append-only. Root accepted dates remain the cancellation anchors for future changes. Later
modification code must preserve those anchors and add explicit proposed-change/history details
rather than mutate accepted snapshots. Adding services/guests/rooms does not itself consume an
existing item's date-rescheduling allowance. Exceeding the allowance requires management help.

Optional item dates are reserved for later coordinated use. Null currently means the booking
header dates. Once independent dates are enabled, inventory must use item intervals and header
dates must be their envelope. This is not active in Phase 1.

## Ownership and guest capabilities

`Booking.UserId` is nullable for future guest ownership. The database requires legacy bookings
to keep account ownership; payment-enabled bookings must have exactly one account or guest
checkout identity. Account ownership/workflow cannot be rewritten through normal EF mutations.

Guest verification challenges, hashed purpose-bound grants, checkout identities and narrow
balance-payment capabilities are separate from Identity and account recovery. A verified grant
is consumed under a SQL lock and binds exactly one request ID/payload hash. Exact retries return
that same checkout identity. Different guests do not rely on a null UserId uniqueness scope.
Balance capabilities are expiring/revocable, purpose-bound and single-use. The eventual payment
workflow must consume them in the same transaction as its durable intent. There is no OTP sender
or anonymous booking endpoint yet, and no guest-to-account claiming mechanism.

BookingContact is an immutable snapshot of contact, verification and acceptance evidence. The
checkout phase must create it from verified evidence, not trust a caller-supplied verified flag.

## Accounting

Money supports NGN only, decimal(18,2) persistence and checked integer kobo conversion. Rounding
is to the nearest kobo, midpoint away from zero. Proportional distribution uses largest
remainders; ties use stable item GUID ordering. Distributed amounts reconcile exactly.

PaymentIntent, PaymentAttempt and Payment are different facts. A successful collection requires
matching verified intent/attempt evidence. Provider references and transaction IDs have unique
indexes; provider IDs are strings capable of representing unsigned 64-bit values. IsSimulated
must be true on relevant financial/work/audit records. No live provider or credentials exist.

Internal primitives record simulated staff collections, obligations, allocations, pending
refund-capacity reservations and adjustment reversals. They have no public caller. They require
explicit financial permissions and the shared branch-locked serializable unit of work. External
HTTP/email/provider operations must never be added inside that retried transaction delegate.

Posting example:

| Event | Debit | Credit |
| --- | --- | --- |
| Collection | Collection clearing | Customer credit |
| Accommodation obligation | Guest receivable | Deferred accommodation |
| Service obligation | Guest receivable | Deferred service |
| Allocation | Customer credit | Guest receivable |

Every journal is balanced, posted atomically and append-only. Journal lines cannot be appended
to an already posted entry. Allocation totals cannot exceed the verified collection or target
obligation, and cross-booking/currency allocation is rejected. Excess remains customer credit,
not revenue. Accepted card authorization is not collection; quoted booking value is not revenue.
Earning accommodation/service revenue requires the later fulfillment/recognition workflow.

FinancialBalanceReader separates journal-backed accommodation/folio balances, collections,
unallocated credit, earned revenue and pending/completed refunds. Legacy standing remains
explicitly unassessed; it does not invent historical payments or receivables from Totalprice.

Adjustment reversals link the original entry and swap its lines. They are idempotent, unique
per original and cannot reverse an already allocated obligation. Collections/allocations require
their typed later correction/refund workflow; a naked reversal cannot contradict their records.

Refund requests retain submission time, accepted snapshot and calculation evidence. Capacity
reservation is not approval or completion. Concurrent requests cannot exceed original allocated
payments or a guest-cancellation policy cap. Rejected/released requests release capacity;
uncertain/failed requests retain it until explicit resolution. Hotel cancellations and erroneous
or duplicate payments are separate reasons and are not automatically given guest deductions.
Refund provider processing, service fulfillment/refund rules and penalty approval/charging remain
later-phase workflows. Partially prepaid no-show calculation retains paid money and waives the
unpaid remainder. The NGN 50 authorization-verification transaction is an accommodation credit,
not a security deposit or the 50% booking payment.

## Security, retention and permissions

Reusable authorization is persisted in a field-only property protected with the distinct
`IGES.Finance.PaystackTestAuthorization.v1` Data Protection purpose. It is absent from both JSON
serializers. No PAN, CVV, PIN, payment OTP or banking password fields exist. Work payloads use a
separate protection purpose. Existing production Data Protection configuration is unchanged.
Before real test authorization storage, verify durable keys, backup/recovery and process identity;
do not generate a replacement production key ring as part of deployment.

FinancialPermissions requires explicit branch grants plus branch assignment (or system-admin
scope). Hotel Admin role alone grants no financial capability; even system Administrators need
explicit operational grants. Only system Administrators grant/revoke permissions. Self-review
is denied except for an explicit system-admin exception with a reason and staged audit event.
Future decision workflows must commit that event atomically with the actual decision.
Recording a simulated bank transfer additionally requires the distinct transfer-verification
grant and writes its own permanent verification audit event in the collection transaction.

Audit records are permanent data, not Serilog replacements. The audit writer and persistence
guard redact non-allowlisted/untyped values and recognizable secrets/links from reasons. Never
put arbitrary provider/request bodies into audit fields or identifiers. Action-specific workflow
auditing still belongs with the later workflows.

All new financial relationships use NO ACTION retention. Account-to-booking deletion changes
from cascade to NO ACTION. Failed/uncertain attempts, refund/penalty operations, authorizations
and permission grants also reject ordinary EF deletion; resolve/revoke them instead. SQL
append-only triggers independently protect the published/posted tables.
Country deletion explicitly refuses branches with reservations or
financial audit history. Existing branch/room operational protections remain. Ordinary admin
corrections use reversals/adjustments, not deletion. Database-owner DDL privileges are outside
application-level protection and must not be available to ordinary administrative users.

## Durable work and hosting

DurableWorkItems represents inbox, transactional outbox and scheduled work using an explicit
kind, stable logical key, protected payload, due time, attempts, lease token/expiry, safe failure
classification and completion/review state. Kind/logical-key uniqueness is the database
deduplication backstop. Stage in the same DbContext/transaction as the business change.

Claims use SQL Server UPDLOCK/READPAST/ROWLOCK in a short transaction. Lease tokens fence stale
completion/retry attempts; expired leases recover after a restart. This is at-least-once delivery,
not exactly-once external execution: an old processor can still be alive after its lease expires.
Provider/notification idempotency and reconciliation must protect every future external effect.
Retry a provider-uncertain operation only after resolving the original stable provider reference.

No scheduler endpoint or hosted financial worker is installed. SmarterASP process continuity is
not assumed. Later deployment must verify the actual scheduling plan, authentication, frequency,
timeout, outbound HTTPS, webhook ingress and monitoring. Timestamp-valid unpaid holds must be
evaluated by inventory queries even if a worker is unavailable; payment retries never restart
the original two-hour hold.

## Migration and validation

Migration `20261204224439_FinancialFoundation` adds 23 foundation tables and ten booking/item
columns, updates account/guest uniqueness and ownership constraints, and adds retention/index/
amount/state constraints. Its forward SQL drops no table/column and performs no payment or
acceptance backfill. It relaxes UserId nullability while strengthening account-or-guest rules.
Twelve SQL triggers reject UPDATE/DELETE of published/posted history. Down refuses destructive
rollback once foundation data or future reservation metadata exists; prefer forward corrections.

All 16 pre-existing migration implementations/designers remain unchanged. The model snapshot
was generated with EF 10.0.15. The existing tool manifest was aligned from 11.0.0 to 10.0.15;
the installed global tool already matched the 10.0.15 runtime. No framework upgrade was made.

Review SQL and execution evidence are outside both repositories in
`../output/phase1-20261204`. No production connection, migration, commit, push or deployment is
part of this phase. The original SQL fixtures remain guarded and create only their own disposable
test databases. Historical-schema tests insert historical columns explicitly. SQLite harnesses
register SQL Server-compatible LEN semantics; actual financial concurrency is tested on SQL Server.

Before Phase 2, review the policy-resolution and occupancy structures, keep legacy routes on
their current behavior until coordinated enforcement, and preserve all authentication regressions.
Do not interpret the presence of entities/interfaces as a completed later-phase feature.

## Final verification

The final Release build passed with zero warnings/errors. The complete backend suite passed
263 tests, with zero failures/skips: the original 232 plus 31 foundation cases (21 domain/security
cases and ten real SQL Server integration cases). The final run includes transfer-permission
denial, atomic successful verification/auditing, and all existing authentication/booking tests.
Frontend unit tests passed all 27 cases, its production build passed, and the full browser suite
passed all 102 cases. The frontend repository has no source changes. The existing frontend
bundle-size warning remains.

Final commands, from the respective repository roots:

```powershell
dotnet build NoName_Hotel.sol.sln --configuration Release --no-restore
dotnet test NoName_Hotel.sol.sln --configuration Release --no-build --no-restore --logger 'trx;LogFileName=backend-phase1-accepted.trx' --results-directory '..\output\phase1-20261204'
npm test
npm run build
node node_modules\@playwright\test\cli.js test --output=../output/phase1-20261204/browser-validated
```

The test processes used process-local telemetry opt-out and workspace-local TEMP/TMP for Node
test tools. No production environment settings were changed. Earlier fixture/SQLite/EF tracking
failures were corrected without weakening regression assertions. Disk exhaustion interrupted an
earlier combined run; that run is not counted as verification. Only identified disposable test
databases belonging to this phase were reclaimed, with exact names and creation-time checks.
The final complete runs passed after space was recovered. Logs/TRX and cleanup inventories remain
outside both repositories in `../output/phase1-20261204`.

SHA-256 verification confirms all 31 original implementation/designer files are unchanged
(16 migration implementations; the original PopulateCountries migration has no designer).
The generated model snapshot is the intended exception. The reviewed forward SQL SHA-256 is
`6309F22150D5BC878507D392617E5A745C940D0C114B3EACCCEE50308CE8DE5C`.
No production resources were accessed or migrated, and no commit, push or deployment occurred.
