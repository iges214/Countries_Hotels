using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoName_Hotel.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FinancialFoundation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_AspNetUsers_UserId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_UserId_ClientRequestId",
                table: "Bookings");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "Bookings",
                type: "nvarchar(450)",
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddColumn<Guid>(
                name: "GuestCheckoutId",
                table: "Bookings",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HoldExpiresAtUtc",
                table: "Bookings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "HoldStartedAtUtc",
                table: "Bookings",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Lifecycle",
                table: "Bookings",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Workflow",
                table: "Bookings",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Adults",
                table: "BookingRooms",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Children",
                table: "BookingRooms",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ItemId",
                table: "BookingRooms",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "(NEWID())");

            migrationBuilder.AddColumn<DateOnly>(
                name: "StayFrom",
                table: "BookingRooms",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "StayUntil",
                table: "BookingRooms",
                type: "date",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_BookingRooms_ItemId",
                table: "BookingRooms",
                column: "ItemId");

            migrationBuilder.CreateTable(
                name: "BalancePaymentCapabilities",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    SecretHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConsumedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BalancePaymentCapabilities", x => x.Id);
                    table.CheckConstraint("CK_BalanceCapability_Purpose", "[Purpose] = 'AccommodationBalance.Pay.v1'");
                    table.ForeignKey(
                        name: "FK_BalancePaymentCapabilities_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "BookingContacts",
                columns: table => new
                {
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    FirstName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    EmailVerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TermsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DisclaimerVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BookingContacts", x => x.BookingId);
                    table.ForeignKey(
                        name: "FK_BookingContacts_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "DurableWorkItems",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    LogicalKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    PayloadType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProtectedPayload = table.Column<string>(type: "nvarchar(max)", maxLength: 20000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    DueAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LeaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    LeaseUntilUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    MaximumAttempts = table.Column<int>(type: "int", nullable: false),
                    CompletedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Failure = table.Column<int>(type: "int", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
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
                name: "FinancialAuditEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ActorType = table.Column<int>(type: "int", nullable: false),
                    Action = table.Column<int>(type: "int", nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    CorrelationId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    OccurredAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PreviousValues = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    NewValues = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    IsAdministratorException = table.Column<bool>(type: "bit", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialAuditEvents", x => x.Id);
                    table.CheckConstraint("CK_FinancialAuditEvents_Action", "[Action] IN (1,2,3,4,5,6,7,8,9,10,11)");
                    table.CheckConstraint("CK_FinancialAuditEvents_ActorType", "[ActorType] IN (1,2)");
                    table.CheckConstraint("CK_FinancialAuditEvents_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_FinancialAuditEvents_Hotels_HotelId",
                        column: x => x.HotelId,
                        principalTable: "Hotels",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "FinancialPermissionGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Permission = table.Column<int>(type: "int", nullable: false),
                    GrantedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    GrantedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FinancialPermissionGrants", x => x.Id);
                    table.CheckConstraint("CK_FinancialPermissionGrants_Permission", "[Permission] IN (1,2,3,4,5,6,7,8,9,10,11,12,13,14,15)");
                    table.ForeignKey(
                        name: "FK_FinancialPermissionGrants_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_FinancialPermissionGrants_Hotels_HotelId",
                        column: x => x.HotelId,
                        principalTable: "Hotels",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "GuestEmailChallenges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ProtectedCodeVerifier = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FailedAttempts = table.Column<int>(type: "int", nullable: false),
                    MaximumAttempts = table.Column<int>(type: "int", nullable: false),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestEmailChallenges", x => x.Id);
                    table.CheckConstraint("CK_GuestChallenge_Attempts", "[MaximumAttempts] BETWEEN 1 AND 10 AND [FailedAttempts] BETWEEN 0 AND [MaximumAttempts] AND [Purpose] = 'GuestCheckout.Email.v1'");
                });

            migrationBuilder.CreateTable(
                name: "JournalEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    HotelId = table.Column<int>(type: "int", nullable: false),
                    SourceKey = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    ReversesEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    PostedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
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
                name: "PaymentIntents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    OperationKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Purpose = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReservationVersion = table.Column<byte[]>(type: "varbinary(8)", maxLength: 8, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentIntents", x => x.Id);
                    table.CheckConstraint("CK_PaymentIntent_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_PaymentIntents_Purpose", "[Purpose] IN (1,2,3,4,5,6,7,8,9)");
                    table.CheckConstraint("CK_PaymentIntents_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_PaymentIntents_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ReservationPolicyVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PolicyKey = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    EffectiveFromUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PublishedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    RulesJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReservationPolicyVersions", x => x.Id);
                    table.CheckConstraint("CK_Policy_Version", "[Version] > 0 AND [Category] BETWEEN 1 AND 4 AND [EffectiveFromUtc] >= [PublishedAtUtc]");
                });

            migrationBuilder.CreateTable(
                name: "GuestVerificationGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChallengeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SecretHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    ExpiresAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConsumedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestVerificationGrants", x => x.Id);
                    table.CheckConstraint("CK_GuestGrant_Purpose", "[Purpose] = 'GuestCheckout.Create.v1'");
                    table.ForeignKey(
                        name: "FK_GuestVerificationGrants_GuestEmailChallenges_ChallengeId",
                        column: x => x.ChallengeId,
                        principalTable: "GuestEmailChallenges",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "PaymentAttempts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ProviderTransactionId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAttempts", x => x.Id);
                    table.CheckConstraint("CK_PaymentAttempts_Provider", "[Provider] IN (1,2)");
                    table.CheckConstraint("CK_PaymentAttempts_Simulation", "[IsSimulated] = 1");
                    table.CheckConstraint("CK_PaymentAttempts_Status", "[Status] IN (1,2,3,4,5,6)");
                    table.ForeignKey(
                        name: "FK_PaymentAttempts_PaymentIntents_IntentId",
                        column: x => x.IntentId,
                        principalTable: "PaymentIntents",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "ChargingConsents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Purposes = table.Column<int>(type: "int", nullable: false),
                    ConditionsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    TermsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DisclaimerVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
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
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    PolicyVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    IsTwinRoom = table.Column<bool>(type: "bit", nullable: false),
                    IsHoneymoonSuite = table.Column<bool>(type: "bit", nullable: false),
                    NightlyRate = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    OriginalArrival = table.Column<DateOnly>(type: "date", nullable: false),
                    OriginalDeparture = table.Column<DateOnly>(type: "date", nullable: false),
                    RulesJson = table.Column<string>(type: "nvarchar(max)", maxLength: 8000, nullable: false),
                    TermsVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    DisclaimerVersion = table.Column<string>(type: "nvarchar(80)", maxLength: 80, nullable: false),
                    AcceptedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PreviousSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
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
                name: "GuestCheckoutRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerificationGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClientRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestHash = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GuestCheckoutRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GuestCheckoutRequests_GuestVerificationGrants_VerificationGrantId",
                        column: x => x.VerificationGrantId,
                        principalTable: "GuestVerificationGrants",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "Payments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    VerifiedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Payments", x => x.Id);
                    table.CheckConstraint("CK_Payment_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'");
                    table.CheckConstraint("CK_Payments_Method", "[Method] IN (1,2,3,4,5)");
                    table.CheckConstraint("CK_Payments_Simulation", "[IsSimulated] = 1");
                    table.ForeignKey(
                        name: "FK_Payments_Bookings_BookingId",
                        column: x => x.BookingId,
                        principalTable: "Bookings",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_Payments_PaymentAttempts_AttemptId",
                        column: x => x.AttemptId,
                        principalTable: "PaymentAttempts",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateTable(
                name: "CardAuthorizations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConsentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    ProviderCustomerId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    TransactionEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                    Brand = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    LastFour = table.Column<string>(type: "nvarchar(4)", maxLength: 4, nullable: false),
                    ExpiryMonth = table.Column<int>(type: "int", nullable: false),
                    ExpiryYear = table.Column<int>(type: "int", nullable: false),
                    Reusable = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReplacesAuthorizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevokedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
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
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OfferingId = table.Column<int>(type: "int", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    SourceKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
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
                    BookingId = table.Column<int>(type: "int", nullable: false),
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    AccommodationBasis = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    PaidCredit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    AssessedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RequestedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ApprovedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ConsentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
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
                    ItemSnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    EventKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RequestedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    EligibleAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RequestedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ReviewedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ReviewedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CalculationEvidence = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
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
                    EntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObligationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Account = table.Column<int>(type: "int", nullable: false),
                    Debit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Credit = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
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
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObligationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true),
                    CreatedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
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
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Provider = table.Column<int>(type: "int", nullable: false),
                    Reference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ProviderRefundId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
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
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentAllocationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    CurrencyCode = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    IsSimulated = table.Column<bool>(type: "bit", nullable: false, defaultValue: true)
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
                name: "IX_Bookings_GuestCheckoutId",
                table: "Bookings",
                column: "GuestCheckoutId",
                unique: true,
                filter: "[GuestCheckoutId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_UserId_ClientRequestId",
                table: "Bookings",
                columns: new[] { "UserId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL AND [UserId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_Workflow_Lifecycle_HoldExpiresAtUtc",
                table: "Bookings",
                columns: new[] { "Workflow", "Lifecycle", "HoldExpiresAtUtc" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_Hold",
                table: "Bookings",
                sql: "([HoldStartedAtUtc] IS NULL AND [HoldExpiresAtUtc] IS NULL AND ([Lifecycle] IS NULL OR [Lifecycle] <> 1)) OR ([Workflow] = 1 AND [HoldStartedAtUtc] IS NOT NULL AND [HoldExpiresAtUtc] IS NOT NULL AND [HoldExpiresAtUtc] > [HoldStartedAtUtc])");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_Lifecycle",
                table: "Bookings",
                sql: "[Lifecycle] IN (1,2,3,4,5)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_Workflow",
                table: "Bookings",
                sql: "[Workflow] IN (0,1)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings",
                sql: "([Workflow] = 0 AND [UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL AND [Lifecycle] IS NULL) OR ([Workflow] = 1 AND [Lifecycle] BETWEEN 1 AND 5 AND (([UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL) OR ([UserId] IS NULL AND [GuestCheckoutId] IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BookingRooms_Ages",
                table: "BookingRooms",
                sql: "([Adults] IS NULL AND [Children] IS NULL) OR ([Adults] IS NOT NULL AND [Children] IS NOT NULL AND [Adults] >= 0 AND [Children] >= 0 AND [Adults] + [Children] > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_BookingRooms_ItemDates",
                table: "BookingRooms",
                sql: "([StayFrom] IS NULL AND [StayUntil] IS NULL) OR ([StayFrom] IS NOT NULL AND [StayUntil] IS NOT NULL AND [StayUntil] > [StayFrom])");

            migrationBuilder.CreateIndex(
                name: "IX_BalancePaymentCapabilities_BookingId",
                table: "BalancePaymentCapabilities",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_BalancePaymentCapabilities_SecretHash",
                table: "BalancePaymentCapabilities",
                column: "SecretHash",
                unique: true);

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
                name: "IX_FinancialAuditEvents_HotelId_OccurredAtUtc",
                table: "FinancialAuditEvents",
                columns: new[] { "HotelId", "OccurredAtUtc" });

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
                name: "IX_FinancialPermissionGrants_HotelId_UserId_Permission",
                table: "FinancialPermissionGrants",
                columns: new[] { "HotelId", "UserId", "Permission" },
                unique: true,
                filter: "[RevokedAtUtc] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FinancialPermissionGrants_UserId",
                table: "FinancialPermissionGrants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_GuestCheckoutRequests_VerificationGrantId",
                table: "GuestCheckoutRequests",
                column: "VerificationGrantId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestCheckoutRequests_VerificationGrantId_ClientRequestId",
                table: "GuestCheckoutRequests",
                columns: new[] { "VerificationGrantId", "ClientRequestId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestEmailChallenges_ExpiresAtUtc",
                table: "GuestEmailChallenges",
                column: "ExpiresAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_GuestVerificationGrants_ChallengeId",
                table: "GuestVerificationGrants",
                column: "ChallengeId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GuestVerificationGrants_SecretHash",
                table: "GuestVerificationGrants",
                column: "SecretHash",
                unique: true);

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
                name: "IX_PaymentAttempts_IntentId",
                table: "PaymentAttempts",
                column: "IntentId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempts_Provider_IsSimulated_ProviderTransactionId",
                table: "PaymentAttempts",
                columns: new[] { "Provider", "IsSimulated", "ProviderTransactionId" },
                unique: true,
                filter: "[ProviderTransactionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAttempts_Provider_IsSimulated_Reference",
                table: "PaymentAttempts",
                columns: new[] { "Provider", "IsSimulated", "Reference" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentIntents_BookingId_OperationKey",
                table: "PaymentIntents",
                columns: new[] { "BookingId", "OperationKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_AttemptId",
                table: "Payments",
                column: "AttemptId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Payments_BookingId",
                table: "Payments",
                column: "BookingId");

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

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_AspNetUsers_UserId",
                table: "Bookings",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_GuestCheckoutRequests_GuestCheckoutId",
                table: "Bookings",
                column: "GuestCheckoutId",
                principalTable: "GuestCheckoutRequests",
                principalColumn: "Id");
            // No historical financial/acceptance backfill: Workflow defaults to Legacy, and
            // ItemId is technical identity only. Posted history is immutable in SQL as well as EF.
            foreach (var table in new[] { "BookingContacts", "ReservationPolicyVersions", "ReservationItemSnapshots", "PaymentIntents", "Payments", "FinancialObligations", "PaymentAllocations", "ChargingConsents", "RefundAllocations", "JournalEntries", "JournalLines", "FinancialAuditEvents" })
                migrationBuilder.Sql($"EXEC(N'CREATE TRIGGER [TR_{table}_AppendOnly] ON [{table}] INSTEAD OF UPDATE, DELETE AS BEGIN SET NOCOUNT ON; THROW 51301, ''Financial records are append-only; use a new version, reversal or adjustment.'', 1; END')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Refuse destructive rollback after any foundation feature has been used.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM Bookings WHERE Workflow <> 0 OR UserId IS NULL)
                  OR EXISTS (SELECT 1 FROM BookingRooms WHERE Adults IS NOT NULL OR Children IS NOT NULL OR StayFrom IS NOT NULL OR StayUntil IS NOT NULL)
                  OR EXISTS (SELECT 1 FROM Payments) OR EXISTS (SELECT 1 FROM JournalEntries)
                  OR EXISTS (SELECT 1 FROM FinancialAuditEvents) OR EXISTS (SELECT 1 FROM ReservationPolicyVersions)
                  OR EXISTS (SELECT 1 FROM GuestEmailChallenges) OR EXISTS (SELECT 1 FROM BalancePaymentCapabilities)
                  OR EXISTS (SELECT 1 FROM FinancialObligations) OR EXISTS (SELECT 1 FROM PaymentIntents)
                  OR EXISTS (SELECT 1 FROM BookingContacts) OR EXISTS (SELECT 1 FROM DurableWorkItems)
                  OR EXISTS (SELECT 1 FROM FinancialPermissionGrants)
                    THROW 51302, 'Financial foundation is in use; destructive rollback is refused. Use a reviewed forward correction.', 1;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_AspNetUsers_UserId",
                table: "Bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_Bookings_GuestCheckoutRequests_GuestCheckoutId",
                table: "Bookings");

            migrationBuilder.DropTable(
                name: "BalancePaymentCapabilities");

            migrationBuilder.DropTable(
                name: "BookingContacts");

            migrationBuilder.DropTable(
                name: "CardAuthorizations");

            migrationBuilder.DropTable(
                name: "DurableWorkItems");

            migrationBuilder.DropTable(
                name: "FinancialAuditEvents");

            migrationBuilder.DropTable(
                name: "FinancialPermissionGrants");

            migrationBuilder.DropTable(
                name: "GuestCheckoutRequests");

            migrationBuilder.DropTable(
                name: "JournalLines");

            migrationBuilder.DropTable(
                name: "PenaltyAssessments");

            migrationBuilder.DropTable(
                name: "RefundAllocations");

            migrationBuilder.DropTable(
                name: "RefundOperations");

            migrationBuilder.DropTable(
                name: "GuestVerificationGrants");

            migrationBuilder.DropTable(
                name: "JournalEntries");

            migrationBuilder.DropTable(
                name: "ChargingConsents");

            migrationBuilder.DropTable(
                name: "PaymentAllocations");

            migrationBuilder.DropTable(
                name: "RefundRequests");

            migrationBuilder.DropTable(
                name: "GuestEmailChallenges");

            migrationBuilder.DropTable(
                name: "FinancialObligations");

            migrationBuilder.DropTable(
                name: "Payments");

            migrationBuilder.DropTable(
                name: "ReservationItemSnapshots");

            migrationBuilder.DropTable(
                name: "PaymentAttempts");

            migrationBuilder.DropTable(
                name: "ReservationPolicyVersions");

            migrationBuilder.DropTable(
                name: "PaymentIntents");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_GuestCheckoutId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_UserId_ClientRequestId",
                table: "Bookings");

            migrationBuilder.DropIndex(
                name: "IX_Bookings_Workflow_Lifecycle_HoldExpiresAtUtc",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_Hold",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_Lifecycle",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_Workflow",
                table: "Bookings");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Bookings_WorkflowOwner",
                table: "Bookings");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_BookingRooms_ItemId",
                table: "BookingRooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BookingRooms_Ages",
                table: "BookingRooms");

            migrationBuilder.DropCheckConstraint(
                name: "CK_BookingRooms_ItemDates",
                table: "BookingRooms");

            migrationBuilder.DropColumn(
                name: "GuestCheckoutId",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "HoldExpiresAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "HoldStartedAtUtc",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "Lifecycle",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "Workflow",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "Adults",
                table: "BookingRooms");

            migrationBuilder.DropColumn(
                name: "Children",
                table: "BookingRooms");

            migrationBuilder.DropColumn(
                name: "ItemId",
                table: "BookingRooms");

            migrationBuilder.DropColumn(
                name: "StayFrom",
                table: "BookingRooms");

            migrationBuilder.DropColumn(
                name: "StayUntil",
                table: "BookingRooms");

            migrationBuilder.AlterColumn<string>(
                name: "UserId",
                table: "Bookings",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Bookings_UserId_ClientRequestId",
                table: "Bookings",
                columns: new[] { "UserId", "ClientRequestId" },
                unique: true,
                filter: "[ClientRequestId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Bookings_AspNetUsers_UserId",
                table: "Bookings",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
