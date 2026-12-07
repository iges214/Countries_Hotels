using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoName_Hotel.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SimplifyBookingFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Keep the checks and drops in the same EF migration transaction.
            foreach (var table in new[] { "CardAuthorizations", "DurableWorkItems", "JournalLines", "PenaltyAssessments", "RefundAllocations", "RefundOperations", "JournalEntries", "ChargingConsents", "PaymentAllocations", "RefundRequests", "FinancialObligations", "ReservationItemSnapshots", "ReservationPolicyVersions" })
                migrationBuilder.Sql($"IF EXISTS (SELECT 1 FROM [dbo].[{table}] WITH (TABLOCKX, HOLDLOCK)) THROW 51400, 'Portfolio migration stopped: {table} contains data. Preserve and reconcile it before retrying.', 1;");

            migrationBuilder.DropTable(
                name: "CardAuthorizations");

            migrationBuilder.DropTable(
                name: "DurableWorkItems");

            migrationBuilder.DropTable(
                name: "JournalLines");

            migrationBuilder.DropTable(
                name: "PenaltyAssessments");

            migrationBuilder.DropTable(
                name: "RefundAllocations");

            migrationBuilder.DropTable(
                name: "RefundOperations");

            migrationBuilder.DropTable(
                name: "JournalEntries");

            migrationBuilder.DropTable(
                name: "ChargingConsents");

            migrationBuilder.DropTable(
                name: "PaymentAllocations");

            migrationBuilder.DropTable(
                name: "RefundRequests");

            migrationBuilder.DropTable(
                name: "FinancialObligations");

            migrationBuilder.DropTable(
                name: "ReservationItemSnapshots");

            migrationBuilder.DropTable(
                name: "ReservationPolicyVersions");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DurableWorkItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Failure = table.Column<int>(type: "int", nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: true),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LogicalKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    MaximumAttempts = table.Column<int>(type: "int", nullable: false),
                    PayloadType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProtectedPayload = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DurableWorkItems", x => x.Id);
                    table.CheckConstraint("CK_DurableWorkItems_Failure", "[Failure] IN (0,1,2,3,4)");
                    table.CheckConstraint("CK_DurableWorkItems_Kind", "[Kind] IN (1,2,3)");
                    table.CheckConstraint("CK_DurableWorkItems_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_DurableWorkItems_Status", "[Status] IN (1,2,3,4)");
                    table.CheckConstraint("CK_Work_Lease", "[Attempts] >= 0 AND [MaximumAttempts] BETWEEN 1 AND 100 AND (([Status] = 2 AND [LeaseId] IS NOT NULL AND [LeaseUntilUtc] IS NOT NULL) OR ([Status] <> 2 AND [LeaseId] IS NULL AND [LeaseUntilUtc] IS NULL))");
                    table.ForeignKey(
                        name: "FK_DurableWorkItems_Hotels_HotelId",
                        column: x => x.HotelId,
                        principalTable: "Hotels",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "JournalEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    PostedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ReversesEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SourceKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalEntries", x => x.Id);
                    table.CheckConstraint("CK_JournalEntries_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_JournalEntries_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JournalEntries_Hotels_HotelId",
                        column: x => x.HotelId,
                        principalTable: "Hotels",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JournalEntries_JournalEntries_ReversesEntryId",
                        column: x => x.ReversesEntryId,
                        principalTable: "JournalEntries",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ReservationPolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PolicyKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RulesJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationPolicyVersions", x => x.Id);
                    table.CheckConstraint("CK_Policy_Version", "[Version] > 0 AND [Category] BETWEEN 1 AND 4 AND [EffectiveFromUtc] >= [PublishedAtUtc]");
                });

            migrationBuilder.CreateTable(
                name: "ChargingConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    ConditionsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DisclaimerVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purposes = table.Column<int>(type: "int", nullable: false),
                    TermsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChargingConsents", x => x.Id);
                    table.CheckConstraint("CK_ChargingConsents_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_Consent_Purposes", "[Purposes] BETWEEN 1 AND 7");
                    table.ForeignKey(
                        name: "FK_ChargingConsents_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ChargingConsents_ReservationPolicyVersions_PolicyVersionId",
                        column: x => x.PolicyVersionId,
                        principalTable: "ReservationPolicyVersions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ReservationItemSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    DisclaimerVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    IsHoneymoonSuite = table.Column<bool>(type: "bit", nullable: false),
                    IsTwinRoom = table.Column<bool>(type: "bit", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NightlyRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OriginalArrival = table.Column<DateOnly>(type: "date", nullable: false),
                    OriginalDeparture = table.Column<DateOnly>(type: "date", nullable: false),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PreviousSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RulesJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false),
                    TermsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationItemSnapshots", x => x.Id);
                    table.CheckConstraint("CK_ItemSnapshot_Valid", "[Version] > 0 AND [Category] BETWEEN 1 AND 4 AND [NightlyRate] > 0 AND [CurrencyCode] = 'NGN' AND [OriginalDeparture] > [OriginalArrival]");
                    table.ForeignKey(
                        name: "FK_ReservationItemSnapshots_BookingRooms_ItemId",
                        column: x => x.ItemId,
                        principalTable: "BookingRooms",
                        principalColumn: "ItemId");
                    table.ForeignKey(
                        name: "FK_ReservationItemSnapshots_ReservationItemSnapshots_PreviousSnapshotId",
                        column: x => x.PreviousSnapshotId,
                        principalTable: "ReservationItemSnapshots",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ReservationItemSnapshots_ReservationPolicyVersions_PolicyVersionId",
                        column: x => x.PolicyVersionId,
                        principalTable: "ReservationPolicyVersions",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CardAuthorizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ConsentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpiryMonth = table.Column<int>(type: "int", nullable: false),
                    ExpiryYear = table.Column<int>(type: "int", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    LastFour = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    ProviderCustomerId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    ReplacesAuthorizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reusable = table.Column<bool>(type: "bit", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    TransactionEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    ProtectedToken = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CardAuthorizations", x => x.Id);
                    table.CheckConstraint("CK_Authorization_TestCard", "[Provider] = 1 AND [ExpiryMonth] BETWEEN 1 AND 12 AND [ExpiryYear] BETWEEN 2000 AND 9999 AND LEN([LastFour]) = 4 AND [LastFour] NOT LIKE '%[^0-9]%' AND ([Status] <> 2 OR [Reusable] = 1)");
                    table.CheckConstraint("CK_CardAuthorizations_Provider", "[Provider] IN (1,2)");
                    table.CheckConstraint("CK_CardAuthorizations_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_CardAuthorizations_Status", "[Status] IN (1,2,3,4)");
                    table.ForeignKey(
                        name: "FK_CardAuthorizations_CardAuthorizations_ReplacesAuthorizationId",
                        column: x => x.ReplacesAuthorizationId,
                        principalTable: "CardAuthorizations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_CardAuthorizations_ChargingConsents_ConsentId",
                        column: x => x.ConsentId,
                        principalTable: "ChargingConsents",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FinancialObligations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    OfferingId = table.Column<int>(type: "int", nullable: true),
                    SourceKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialObligations", x => x.Id);
                    table.CheckConstraint("CK_FinancialObligation_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_FinancialObligations_Kind", "[Kind] IN (1,2,3,4,5,6,7)");
                    table.CheckConstraint("CK_FinancialObligations_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_FinancialObligations_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinancialObligations_BranchOfferings_OfferingId",
                        column: x => x.OfferingId,
                        principalTable: "BranchOfferings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinancialObligations_ReservationItemSnapshots_ItemSnapshotId",
                        column: x => x.ItemSnapshotId,
                        principalTable: "ReservationItemSnapshots",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PenaltyAssessments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccommodationBasis = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ApprovedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    AssessedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    ConsentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    PaidCredit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RequestedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PenaltyAssessments", x => x.Id);
                    table.CheckConstraint("CK_Penalty_Amounts", "[AccommodationBasis] > 0 AND [PaidCredit] >= 0 AND [AssessedAmount] >= 0 AND [AssessedAmount] <= [AccommodationBasis] AND [Kind] IN (5,6) AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_PenaltyAssessments_Kind", "[Kind] IN (1,2,3,4,5,6,7)");
                    table.CheckConstraint("CK_PenaltyAssessments_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_PenaltyAssessments_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PenaltyAssessments_ChargingConsents_ConsentId",
                        column: x => x.ConsentId,
                        principalTable: "ChargingConsents",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PenaltyAssessments_ReservationItemSnapshots_ItemSnapshotId",
                        column: x => x.ItemSnapshotId,
                        principalTable: "ReservationItemSnapshots",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefundRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    CalculationEvidence = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    EligibleAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    RequestedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    RequestedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundRequests", x => x.Id);
                    table.CheckConstraint("CK_Refund_Amounts", "[RequestedAmount] > 0 AND [EligibleAmount] >= [RequestedAmount] AND [CurrencyCode] = 'NGN' AND ([Kind] <> 1 OR [ItemSnapshotId] IS NOT NULL)");
                    table.CheckConstraint("CK_RefundRequests_Kind", "[Kind] IN (1,2,3,4,5,6)");
                    table.CheckConstraint("CK_RefundRequests_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_RefundRequests_Status", "[Status] IN (1,2,3,4,5,6,7,8)");
                    table.ForeignKey(
                        name: "FK_RefundRequests_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RefundRequests_ReservationItemSnapshots_ItemSnapshotId",
                        column: x => x.ItemSnapshotId,
                        principalTable: "ReservationItemSnapshots",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "JournalLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Account = table.Column<int>(type: "int", nullable: false),
                    Credit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Debit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObligationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalLines", x => x.Id);
                    table.CheckConstraint("CK_JournalLine_Side", "([Debit] > 0 AND [Credit] = 0) OR ([Credit] > 0 AND [Debit] = 0)");
                    table.CheckConstraint("CK_JournalLines_Account", "[Account] IN (1,2,3,4,5,6,7,8,9,10)");
                    table.ForeignKey(
                        name: "FK_JournalLines_FinancialObligations_ObligationId",
                        column: x => x.ObligationId,
                        principalTable: "FinancialObligations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_JournalLines_JournalEntries_EntryId",
                        column: x => x.EntryId,
                        principalTable: "JournalEntries",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    ObligationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocations", x => x.Id);
                    table.CheckConstraint("CK_PaymentAllocation_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_PaymentAllocations_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_FinancialObligations_ObligationId",
                        column: x => x.ObligationId,
                        principalTable: "FinancialObligations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefundOperations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    ProviderRefundId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Reference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundOperations", x => x.Id);
                    table.CheckConstraint("CK_RefundOperations_Provider", "[Provider] IN (1,2)");
                    table.CheckConstraint("CK_RefundOperations_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_RefundOperations_Status", "[Status] IN (1,2,3,4,5,6,7,8)");
                    table.ForeignKey(
                        name: "FK_RefundOperations_RefundRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "RefundRequests",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "RefundAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    PaymentAllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RefundAllocations", x => x.Id);
                    table.CheckConstraint("CK_RefundAllocation_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_RefundAllocations_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_RefundAllocations_PaymentAllocations_PaymentAllocationId",
                        column: x => x.PaymentAllocationId,
                        principalTable: "PaymentAllocations",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_RefundAllocations_RefundRequests_RequestId",
                        column: x => x.RequestId,
                        principalTable: "RefundRequests",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_CardAuthorizations_ConsentId",
                table: "CardAuthorizations",
                column: "ConsentId");

            migrationBuilder.CreateIndex(
                name: "IX_CardAuthorizations_ReplacesAuthorizationId",
                table: "CardAuthorizations",
                column: "ReplacesAuthorizationId",
                unique: true,
                filter: "[ReplacesAuthorizationId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ChargingConsents_BookingId",
                table: "ChargingConsents",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_ChargingConsents_PolicyVersionId",
                table: "ChargingConsents",
                column: "PolicyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_DurableWorkItems_HotelId",
                table: "DurableWorkItems",
                column: "HotelId");

            migrationBuilder.CreateIndex(
                name: "IX_DurableWorkItems_Kind_LogicalKey",
                table: "DurableWorkItems",
                columns: new[] { "Kind", "LogicalKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DurableWorkItems_Status_DueAtUtc_LeaseUntilUtc",
                table: "DurableWorkItems",
                columns: new[] { "Status", "DueAtUtc", "LeaseUntilUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_FinancialObligations_BookingId_SourceKey",
                table: "FinancialObligations",
                columns: new[] { "BookingId", "SourceKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FinancialObligations_ItemSnapshotId",
                table: "FinancialObligations",
                column: "ItemSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialObligations_OfferingId",
                table: "FinancialObligations",
                column: "OfferingId");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_BookingId",
                table: "JournalEntries",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_HotelId_PostedAtUtc",
                table: "JournalEntries",
                columns: new[] { "HotelId", "PostedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_ReversesEntryId",
                table: "JournalEntries",
                column: "ReversesEntryId",
                unique: true,
                filter: "[ReversesEntryId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_JournalEntries_SourceKey",
                table: "JournalEntries",
                column: "SourceKey",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JournalLines_EntryId",
                table: "JournalLines",
                column: "EntryId");

            migrationBuilder.CreateIndex(
                name: "IX_JournalLines_ObligationId",
                table: "JournalLines",
                column: "ObligationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_ObligationId",
                table: "PaymentAllocations",
                column: "ObligationId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId_OperationKey",
                table: "PaymentAllocations",
                columns: new[] { "PaymentId", "OperationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyAssessments_BookingId_ItemSnapshotId_EventKey",
                table: "PenaltyAssessments",
                columns: new[] { "BookingId", "ItemSnapshotId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyAssessments_ConsentId",
                table: "PenaltyAssessments",
                column: "ConsentId");

            migrationBuilder.CreateIndex(
                name: "IX_PenaltyAssessments_ItemSnapshotId",
                table: "PenaltyAssessments",
                column: "ItemSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_RefundAllocations_PaymentAllocationId",
                table: "RefundAllocations",
                column: "PaymentAllocationId");

            migrationBuilder.CreateIndex(
                name: "IX_RefundAllocations_RequestId_PaymentAllocationId",
                table: "RefundAllocations",
                columns: new[] { "RequestId", "PaymentAllocationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundOperations_Provider_IsSimulated_Reference",
                table: "RefundOperations",
                columns: new[] { "Provider", "IsSimulated", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundOperations_RequestId",
                table: "RefundOperations",
                column: "RequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundRequests_BookingId_EventKey",
                table: "RefundRequests",
                columns: new[] { "BookingId", "EventKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefundRequests_ItemSnapshotId",
                table: "RefundRequests",
                column: "ItemSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationItemSnapshots_ItemId_Version",
                table: "ReservationItemSnapshots",
                columns: new[] { "ItemId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationItemSnapshots_PolicyVersionId",
                table: "ReservationItemSnapshots",
                column: "PolicyVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationItemSnapshots_PreviousSnapshotId",
                table: "ReservationItemSnapshots",
                column: "PreviousSnapshotId");

            migrationBuilder.CreateIndex(
                name: "IX_ReservationPolicyVersions_Category_EffectiveFromUtc",
                table: "ReservationPolicyVersions",
                columns: new[] { "Category", "EffectiveFromUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReservationPolicyVersions_PolicyKey_Version",
                table: "ReservationPolicyVersions",
                columns: new[] { "PolicyKey", "Version" },
                unique: true);
            foreach (var table in new[] { "JournalLines", "RefundAllocations", "JournalEntries", "ChargingConsents", "PaymentAllocations", "FinancialObligations", "ReservationItemSnapshots", "ReservationPolicyVersions" })
                migrationBuilder.Sql($"EXEC(N'CREATE TRIGGER [TR_{table}_AppendOnly] ON [{table}] INSTEAD OF UPDATE, DELETE AS BEGIN SET NOCOUNT ON; THROW 51301, ''Financial records are append-only; use a new version, reversal or adjustment.'', 1; END')");
        }
    }
}
