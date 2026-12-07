using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Domain.Finance;

namespace NoName_Hotel.Infrastructure.Data.Configuration;

public static class FinancialFoundationConfiguration
{
    public static void ConfigureFinancialFoundation(this ModelBuilder b)
    {
        var booking = b.Entity<Booking>();
        booking.Property(x => x.Workflow).HasDefaultValue(ReservationWorkflow.Legacy);
        booking.Property(x => x.UserId).IsRequired(false);
        booking.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        booking.HasOne<GuestCheckoutRequest>().WithMany().HasForeignKey(x => x.GuestCheckoutId).OnDelete(DeleteBehavior.NoAction);
        booking.HasIndex(x => new { x.UserId, x.ClientRequestId }).IsUnique().HasFilter("[ClientRequestId] IS NOT NULL AND [UserId] IS NOT NULL");
        booking.HasIndex(x => x.GuestCheckoutId).IsUnique().HasFilter("[GuestCheckoutId] IS NOT NULL");
        booking.HasIndex(x => new { x.Workflow, x.Lifecycle, x.HoldExpiresAtUtc });
        booking.ToTable(t =>
        {
            var lifecycles = string.Join(",", Enum.GetValues<ReservationLifecycle>().Select(value => (int)value));
            t.HasCheckConstraint("CK_Bookings_WorkflowOwner", $"([Workflow] = 0 AND [UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL AND [Lifecycle] IS NULL) OR ([Workflow] = 1 AND [Lifecycle] IS NOT NULL AND [Lifecycle] IN ({lifecycles}) AND (([UserId] IS NOT NULL AND [GuestCheckoutId] IS NULL) OR ([UserId] IS NULL AND [GuestCheckoutId] IS NOT NULL)))");
            t.HasCheckConstraint("CK_Bookings_Hold", "([HoldStartedAtUtc] IS NULL AND [HoldExpiresAtUtc] IS NULL AND ([Lifecycle] IS NULL OR [Lifecycle] <> 1)) OR ([Workflow] = 1 AND [HoldStartedAtUtc] IS NOT NULL AND [HoldExpiresAtUtc] IS NOT NULL AND [HoldExpiresAtUtc] > [HoldStartedAtUtc])");
        });
        var item = b.Entity<BookingRoom>();
        item.Property(x => x.ItemId).HasDefaultValueSql("(NEWID())");
        item.HasAlternateKey(x => x.ItemId);
        item.ToTable(t =>
        {
            t.HasCheckConstraint("CK_BookingRooms_Ages", "([Adults] IS NULL AND [Children] IS NULL) OR ([Adults] IS NOT NULL AND [Children] IS NOT NULL AND [Adults] >= 0 AND [Children] >= 0 AND [Adults] + [Children] > 0)");
            t.HasCheckConstraint("CK_BookingRooms_ItemDates", "([StayFrom] IS NULL AND [StayUntil] IS NULL) OR ([StayFrom] IS NOT NULL AND [StayUntil] IS NOT NULL AND [StayUntil] > [StayFrom])");
        });

        var policy = b.Entity<ReservationPolicyVersion>();
        policy.ToTable("ReservationPolicyVersions");
        policy.HasKey(x => x.Id); policy.Property(x => x.PolicyKey).HasMaxLength(80);
        policy.Property(x => x.PublishedBy).HasMaxLength(450); policy.Property(x => x.RulesJson).HasMaxLength(8000);
        policy.HasIndex(x => new { x.PolicyKey, x.Version }).IsUnique();
        policy.HasIndex(x => new { x.Category, x.EffectiveFromUtc }).IsUnique();
        policy.ToTable(t => t.HasCheckConstraint("CK_Policy_Version", "[Version] > 0 AND [Category] BETWEEN 1 AND 4 AND [EffectiveFromUtc] >= [PublishedAtUtc]"));

        var snapshot = b.Entity<ReservationItemSnapshot>(); snapshot.ToTable("ReservationItemSnapshots");
        snapshot.HasOne<BookingRoom>().WithMany().HasForeignKey(x => x.ItemId).HasPrincipalKey(x => x.ItemId).OnDelete(DeleteBehavior.NoAction);
        snapshot.HasOne<ReservationPolicyVersion>().WithMany().HasForeignKey(x => x.PolicyVersionId).OnDelete(DeleteBehavior.NoAction);
        snapshot.HasOne<ReservationItemSnapshot>().WithMany().HasForeignKey(x => x.PreviousSnapshotId).OnDelete(DeleteBehavior.NoAction);
        snapshot.HasIndex(x => new { x.ItemId, x.Version }).IsUnique();
        snapshot.Property(x => x.RulesJson).HasMaxLength(8000); snapshot.Property(x => x.TermsVersion).HasMaxLength(80); snapshot.Property(x => x.DisclaimerVersion).HasMaxLength(80);
        snapshot.Property(x => x.NightlyRate).HasPrecision(18, 2); snapshot.Property(x => x.CurrencyCode).HasMaxLength(3);
        snapshot.ToTable(t => t.HasCheckConstraint("CK_ItemSnapshot_Valid", "[Version] > 0 AND [Category] BETWEEN 1 AND 4 AND [NightlyRate] > 0 AND [CurrencyCode] = 'NGN' AND [OriginalDeparture] > [OriginalArrival]"));

        var contact = b.Entity<BookingContact>(); contact.ToTable("BookingContacts"); contact.HasKey(x => x.BookingId);
        contact.HasOne<Booking>().WithOne().HasForeignKey<BookingContact>(x => x.BookingId).OnDelete(DeleteBehavior.NoAction);
        contact.Property(x => x.FirstName).HasMaxLength(100); contact.Property(x => x.LastName).HasMaxLength(100);
        contact.Property(x => x.Email).HasMaxLength(254); contact.Property(x => x.Phone).HasMaxLength(30);
        contact.Property(x => x.TermsVersion).HasMaxLength(80); contact.Property(x => x.DisclaimerVersion).HasMaxLength(80);

        var challenge = b.Entity<GuestEmailChallenge>(); challenge.ToTable("GuestEmailChallenges");
        challenge.Property(x => x.Email).HasMaxLength(254); challenge.Property(x => x.Purpose).HasMaxLength(40);
        challenge.Property(x => x.ProtectedCodeVerifier).HasMaxLength(2048); challenge.HasIndex(x => x.ExpiresAtUtc);
        challenge.ToTable(t => t.HasCheckConstraint("CK_GuestChallenge_Attempts", "[MaximumAttempts] BETWEEN 1 AND 10 AND [FailedAttempts] BETWEEN 0 AND [MaximumAttempts] AND [Purpose] = 'GuestCheckout.Email.v1'"));
        var grant = b.Entity<GuestVerificationGrant>(); grant.ToTable("GuestVerificationGrants");
        grant.HasOne<GuestEmailChallenge>().WithMany().HasForeignKey(x => x.ChallengeId).OnDelete(DeleteBehavior.NoAction);
        grant.HasIndex(x => x.ChallengeId).IsUnique(); grant.Property(x => x.SecretHash).HasMaxLength(64).IsUnicode(false);
        grant.Property(x => x.Purpose).HasMaxLength(40); grant.HasIndex(x => x.SecretHash).IsUnique();
        grant.ToTable(t => t.HasCheckConstraint("CK_GuestGrant_Purpose", "[Purpose] = 'GuestCheckout.Create.v1'"));
        var checkout = b.Entity<GuestCheckoutRequest>(); checkout.ToTable("GuestCheckoutRequests");
        checkout.HasOne<GuestVerificationGrant>().WithMany().HasForeignKey(x => x.VerificationGrantId).OnDelete(DeleteBehavior.NoAction);
        checkout.HasIndex(x => x.VerificationGrantId).IsUnique();
        checkout.HasIndex(x => new { x.VerificationGrantId, x.ClientRequestId }).IsUnique();
        checkout.Property(x => x.RequestHash).HasMaxLength(64).IsUnicode(false);
        var capability = b.Entity<BalancePaymentCapability>(); capability.ToTable("BalancePaymentCapabilities");
        BookingFk(capability); capability.Property(x => x.SecretHash).HasMaxLength(64).IsUnicode(false); capability.HasIndex(x => x.SecretHash).IsUnique();
        capability.Property(x => x.Purpose).HasMaxLength(40);
        capability.ToTable(t => t.HasCheckConstraint("CK_BalanceCapability_Purpose", "[Purpose] = 'AccommodationBalance.Pay.v1'"));

        var intent = b.Entity<PaymentIntent>(); intent.ToTable("PaymentIntents"); BookingFk(intent); Amount(intent);
        intent.Property(x => x.OperationKey).HasMaxLength(120); intent.HasIndex(x => new { x.BookingId, x.OperationKey }).IsUnique();
        intent.Property(x => x.ReservationVersion).HasMaxLength(8);
        var attempt = b.Entity<PaymentAttempt>(); attempt.ToTable("PaymentAttempts");
        attempt.HasOne<PaymentIntent>().WithMany().HasForeignKey(x => x.IntentId).OnDelete(DeleteBehavior.NoAction);
        attempt.Property(x => x.Reference).HasMaxLength(100); attempt.Property(x => x.ProviderTransactionId).HasMaxLength(64);
        attempt.HasIndex(x => new { x.Provider, x.IsSimulated, x.Reference }).IsUnique();
        attempt.HasIndex(x => new { x.Provider, x.IsSimulated, x.ProviderTransactionId }).IsUnique().HasFilter("[ProviderTransactionId] IS NOT NULL");
        attempt.Property(x => x.RowVersion).IsRowVersion();
        var payment = b.Entity<Payment>(); payment.ToTable("Payments"); BookingFk(payment); Amount(payment);
        payment.HasOne<PaymentAttempt>().WithMany().HasForeignKey(x => x.AttemptId).OnDelete(DeleteBehavior.NoAction); payment.HasIndex(x => x.AttemptId).IsUnique();
        var obligation = b.Entity<FinancialObligation>(); obligation.ToTable("FinancialObligations"); BookingFk(obligation); Amount(obligation);
        obligation.HasOne<ReservationItemSnapshot>().WithMany().HasForeignKey(x => x.ItemSnapshotId).OnDelete(DeleteBehavior.NoAction);
        obligation.HasOne<BranchOffering>().WithMany().HasForeignKey(x => x.OfferingId).OnDelete(DeleteBehavior.NoAction);
        obligation.Property(x => x.SourceKey).HasMaxLength(120); obligation.HasIndex(x => new { x.BookingId, x.SourceKey }).IsUnique();
        var allocation = b.Entity<PaymentAllocation>(); allocation.ToTable("PaymentAllocations"); Amount(allocation);
        allocation.HasOne<Payment>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.NoAction);
        allocation.HasOne<FinancialObligation>().WithMany().HasForeignKey(x => x.ObligationId).OnDelete(DeleteBehavior.NoAction);
        allocation.Property(x => x.OperationKey).HasMaxLength(120); allocation.HasIndex(x => new { x.PaymentId, x.OperationKey }).IsUnique();

        var consent = b.Entity<ChargingConsent>(); consent.ToTable("ChargingConsents"); BookingFk(consent);
        consent.HasOne<ReservationPolicyVersion>().WithMany().HasForeignKey(x => x.PolicyVersionId).OnDelete(DeleteBehavior.NoAction);
        consent.Property(x => x.ConditionsVersion).HasMaxLength(80); consent.Property(x => x.TermsVersion).HasMaxLength(80); consent.Property(x => x.DisclaimerVersion).HasMaxLength(80);
        consent.ToTable(t => t.HasCheckConstraint("CK_Consent_Purposes", "[Purposes] BETWEEN 1 AND 7"));
        var auth = b.Entity<CardAuthorization>(); auth.ToTable("CardAuthorizations");
        auth.HasOne<ChargingConsent>().WithMany().HasForeignKey(x => x.ConsentId).OnDelete(DeleteBehavior.NoAction);
        auth.HasOne<CardAuthorization>().WithMany().HasForeignKey(x => x.ReplacesAuthorizationId).OnDelete(DeleteBehavior.NoAction);
        auth.HasIndex(x => x.ReplacesAuthorizationId).IsUnique().HasFilter("[ReplacesAuthorizationId] IS NOT NULL");
        auth.Property<string>("protectedToken").HasField("protectedToken").HasColumnName("ProtectedToken").HasMaxLength(4096);
        auth.Property(x => x.ProviderCustomerId).HasMaxLength(100); auth.Property(x => x.TransactionEmail).HasMaxLength(254);
        auth.Property(x => x.Brand).HasMaxLength(40); auth.Property(x => x.LastFour).HasMaxLength(4);
        auth.ToTable(t => t.HasCheckConstraint("CK_Authorization_TestCard", "[Provider] = 1 AND [ExpiryMonth] BETWEEN 1 AND 12 AND [ExpiryYear] BETWEEN 2000 AND 9999 AND LEN([LastFour]) = 4 AND [LastFour] NOT LIKE '%[^0-9]%' AND ([Status] <> 2 OR [Reusable] = 1)"));

        var refund = b.Entity<RefundRequest>(); refund.ToTable("RefundRequests"); BookingFk(refund);
        refund.HasOne<ReservationItemSnapshot>().WithMany().HasForeignKey(x => x.ItemSnapshotId).OnDelete(DeleteBehavior.NoAction);
        refund.Property(x => x.RequestedAmount).HasPrecision(18, 2); refund.Property(x => x.EligibleAmount).HasPrecision(18, 2); refund.Property(x => x.CurrencyCode).HasMaxLength(3);
        refund.Property(x => x.RequestedBy).HasMaxLength(450); refund.Property(x => x.ReviewedBy).HasMaxLength(450);
        refund.Property(x => x.CalculationEvidence).HasMaxLength(4000); refund.Property(x => x.EventKey).HasMaxLength(120);
        refund.HasIndex(x => new { x.BookingId, x.EventKey }).IsUnique(); refund.Property(x => x.RowVersion).IsRowVersion();
        refund.ToTable(t => t.HasCheckConstraint("CK_Refund_Amounts", "[RequestedAmount] > 0 AND [EligibleAmount] >= [RequestedAmount] AND [CurrencyCode] = 'NGN' AND ([Kind] <> 1 OR [ItemSnapshotId] IS NOT NULL)"));
        var refundAllocation = b.Entity<RefundAllocation>(); refundAllocation.ToTable("RefundAllocations"); Amount(refundAllocation);
        refundAllocation.HasOne<RefundRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.NoAction);
        refundAllocation.HasOne<PaymentAllocation>().WithMany().HasForeignKey(x => x.PaymentAllocationId).OnDelete(DeleteBehavior.NoAction);
        refundAllocation.HasIndex(x => new { x.RequestId, x.PaymentAllocationId }).IsUnique();
        var operation = b.Entity<RefundOperation>(); operation.ToTable("RefundOperations");
        operation.HasOne<RefundRequest>().WithMany().HasForeignKey(x => x.RequestId).OnDelete(DeleteBehavior.NoAction);
        operation.HasIndex(x => x.RequestId).IsUnique(); operation.Property(x => x.Reference).HasMaxLength(64); operation.Property(x => x.ProviderRefundId).HasMaxLength(64);
        operation.HasIndex(x => new { x.Provider, x.IsSimulated, x.Reference }).IsUnique();
        var penalty = b.Entity<PenaltyAssessment>(); penalty.ToTable("PenaltyAssessments"); BookingFk(penalty);
        penalty.HasOne<ReservationItemSnapshot>().WithMany().HasForeignKey(x => x.ItemSnapshotId).OnDelete(DeleteBehavior.NoAction);
        penalty.HasOne<ChargingConsent>().WithMany().HasForeignKey(x => x.ConsentId).OnDelete(DeleteBehavior.NoAction);
        penalty.Property(x => x.EventKey).HasMaxLength(120); penalty.Property(x => x.RequestedBy).HasMaxLength(450); penalty.Property(x => x.ApprovedBy).HasMaxLength(450);
        penalty.HasIndex(x => new { x.BookingId, x.ItemSnapshotId, x.EventKey }).IsUnique();
        penalty.Property(x => x.AccommodationBasis).HasPrecision(18, 2); penalty.Property(x => x.PaidCredit).HasPrecision(18, 2); penalty.Property(x => x.AssessedAmount).HasPrecision(18, 2); penalty.Property(x => x.CurrencyCode).HasMaxLength(3);
        penalty.ToTable(t => t.HasCheckConstraint("CK_Penalty_Amounts", "[AccommodationBasis] > 0 AND [PaidCredit] >= 0 AND [AssessedAmount] >= 0 AND [AssessedAmount] <= [AccommodationBasis] AND [Kind] IN (5,6) AND [CurrencyCode] = 'NGN'"));

        var journal = b.Entity<JournalEntry>(); journal.ToTable("JournalEntries"); BookingFk(journal);
        journal.HasOne<Hotel>().WithMany().HasForeignKey(x => x.HotelId).OnDelete(DeleteBehavior.NoAction);
        journal.Property(x => x.SourceKey).HasMaxLength(160); journal.Property(x => x.Reason).HasMaxLength(1000); journal.Property(x => x.ActorId).HasMaxLength(450); journal.Property(x => x.CurrencyCode).HasMaxLength(3);
        journal.HasIndex(x => x.SourceKey).IsUnique(); journal.HasIndex(x => new { x.HotelId, x.PostedAtUtc });
        journal.HasOne<JournalEntry>().WithMany().HasForeignKey(x => x.ReversesEntryId).OnDelete(DeleteBehavior.NoAction);
        journal.HasIndex(x => x.ReversesEntryId).IsUnique().HasFilter("[ReversesEntryId] IS NOT NULL");
        var line = b.Entity<JournalLine>(); line.ToTable("JournalLines");
        line.HasOne<JournalEntry>().WithMany(x => x.Lines).HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.NoAction);
        line.HasOne<FinancialObligation>().WithMany().HasForeignKey(x => x.ObligationId).OnDelete(DeleteBehavior.NoAction);
        line.Property(x => x.Debit).HasPrecision(18, 2); line.Property(x => x.Credit).HasPrecision(18, 2);
        line.ToTable(t => t.HasCheckConstraint("CK_JournalLine_Side", "([Debit] > 0 AND [Credit] = 0) OR ([Credit] > 0 AND [Debit] = 0)"));

        var permissions = b.Entity<FinancialPermissionGrant>(); permissions.ToTable("FinancialPermissionGrants");
        permissions.HasOne<Hotel>().WithMany().HasForeignKey(x => x.HotelId).OnDelete(DeleteBehavior.NoAction);
        permissions.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.NoAction);
        permissions.Property(x => x.UserId).HasMaxLength(450); permissions.Property(x => x.GrantedBy).HasMaxLength(450);
        permissions.HasIndex(x => new { x.HotelId, x.UserId, x.Permission }).IsUnique().HasFilter("[RevokedAtUtc] IS NULL"); permissions.Property(x => x.RowVersion).IsRowVersion();
        var audit = b.Entity<FinancialAuditEvent>(); audit.ToTable("FinancialAuditEvents");
        audit.HasOne<Hotel>().WithMany().HasForeignKey(x => x.HotelId).OnDelete(DeleteBehavior.NoAction);
        audit.Property(x => x.ActorId).HasMaxLength(450); audit.Property(x => x.ApprovedBy).HasMaxLength(450);
        audit.Property(x => x.EntityType).HasMaxLength(100); audit.Property(x => x.EntityId).HasMaxLength(100); audit.Property(x => x.CorrelationId).HasMaxLength(120);
        audit.Property(x => x.PreviousValues).HasMaxLength(4000); audit.Property(x => x.NewValues).HasMaxLength(4000); audit.Property(x => x.Reason).HasMaxLength(1000);
        audit.HasIndex(x => new { x.HotelId, x.OccurredAtUtc });

        var work = b.Entity<DurableWorkItem>(); work.ToTable("DurableWorkItems");
        work.HasOne<Hotel>().WithMany().HasForeignKey(x => x.HotelId).OnDelete(DeleteBehavior.NoAction);
        work.Property(x => x.LogicalKey).HasMaxLength(160); work.Property(x => x.PayloadType).HasMaxLength(100); work.Property(x => x.ProtectedPayload).HasMaxLength(20000);
        work.HasIndex(x => new { x.Kind, x.LogicalKey }).IsUnique(); work.HasIndex(x => new { x.Status, x.DueAtUtc, x.LeaseUntilUtc }); work.Property(x => x.RowVersion).IsRowVersion();
        work.ToTable(t => t.HasCheckConstraint("CK_Work_Lease", "[Attempts] >= 0 AND [MaximumAttempts] BETWEEN 1 AND 100 AND (([Status] = 2 AND [LeaseId] IS NOT NULL AND [LeaseUntilUtc] IS NOT NULL) OR ([Status] <> 2 AND [LeaseId] IS NULL AND [LeaseUntilUtc] IS NULL))"));

        foreach (var entity in b.Model.GetEntityTypes().Where(e => typeof(ISimulatedRecord).IsAssignableFrom(e.ClrType)))
        {
            b.Entity(entity.ClrType).Property(nameof(ISimulatedRecord.IsSimulated)).HasDefaultValue(true);
            b.Entity(entity.ClrType).ToTable(t => t.HasCheckConstraint("CK_" + entity.GetTableName() + "_Simulation", "[IsSimulated] = 1"));
        }
        foreach (var entity in b.Model.GetEntityTypes().ToArray())
            foreach (var property in entity.GetProperties().ToArray())
            {
                var enumType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (!enumType.IsEnum || enumType.Namespace != typeof(PaymentProvider).Namespace || enumType.IsDefined(typeof(FlagsAttribute), false)) continue;
                var allowed = string.Join(",", Enum.GetValues(enumType).Cast<object>().Select(Convert.ToInt32));
                b.Entity(entity.ClrType).ToTable(t => t.HasCheckConstraint("CK_" + entity.GetTableName() + "_" + property.Name, "[" + property.Name + "] IN (" + allowed + ")"));
            }
        // SQL Server triggers enforce append-only retention even for direct DML. Disable OUTPUT
        // for those tables because SQL Server disallows bare OUTPUT on trigger-bearing tables.
        foreach (var entity in b.Model.GetEntityTypes().Where(e => typeof(IAppendOnlyRecord).IsAssignableFrom(e.ClrType)
                     || e.ClrType == typeof(ReservationPolicyVersion) || e.ClrType == typeof(ReservationItemSnapshot)))
            b.Entity(entity.ClrType).ToTable(t => { t.HasTrigger("TR_" + entity.GetTableName() + "_AppendOnly"); t.UseSqlOutputClause(false); });
    }
    private static void BookingFk<T>(EntityTypeBuilder<T> entity) where T : class =>
        entity.HasOne<Booking>().WithMany().HasForeignKey("BookingId").OnDelete(DeleteBehavior.NoAction);
    private static void Amount<T>(EntityTypeBuilder<T> entity) where T : class
    {
        entity.Property<decimal>("Amount").HasPrecision(18, 2); entity.Property<string>("CurrencyCode").HasMaxLength(3);
        entity.ToTable(t => t.HasCheckConstraint("CK_" + typeof(T).Name + "_Amount", "[Amount] > 0 AND [CurrencyCode] = 'NGN'"));
    }
}
