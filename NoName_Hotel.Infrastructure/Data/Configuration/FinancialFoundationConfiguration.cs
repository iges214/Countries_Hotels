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
        foreach (var entity in b.Model.GetEntityTypes().Where(e => typeof(IAppendOnlyRecord).IsAssignableFrom(e.ClrType)))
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
