using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using NoName_Hotel.Domain.Entities.Models;
using System.Reflection;
using System.Reflection.Emit;
using NoName_Hotel.Infrastructure.Data.Configuration;

namespace NoName_Hotel.Infrastructure.Data
{
    public class NoName_hotel_DbContext(DbContextOptions<NoName_hotel_DbContext> options) : IdentityDbContext<ApplicationUser>(options)
    {
        public override int SaveChanges(bool acceptAllChangesOnSuccess)
        {
            FinancialPersistenceGuard.ValidateAsync(this, CancellationToken.None).GetAwaiter().GetResult();
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }
        public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        {
            await FinancialPersistenceGuard.ValidateAsync(this, cancellationToken);
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        public DbSet<Country> Countries { get; set; }
        public DbSet<Hotel> Hotels { get; set; }

        public DbSet<ApiKey> ApiKeys { get; set; }

        public DbSet<HotelAdmin> HotelAdmins { get; set; }
        public DbSet<Booking> Bookings { get; set; }
        public DbSet<Room> Rooms { get; set; }
        public DbSet<RoomPhoto> RoomPhotos { get; set; }
        public DbSet<BookingRoom> BookingRooms { get; set; }
        public DbSet<BranchOffering> BranchOfferings { get; set; }
        public DbSet<BranchWebsite> BranchWebsites { get; set; }
        public DbSet<HotelMessage> HotelMessages { get; set; }
        public DbSet<HotelMessageReply> HotelMessageReplies { get; set; }


        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.Entity<PasswordRecoveryRequest>(request =>
            {
                request.ToTable("PasswordRecoveryRequests");
                request.HasIndex(r => new { r.ClaimedAt, r.CreatedAt });
                request.Property(r => r.ProtectedEmail).HasMaxLength(2048);
            });
            builder.Entity<PasswordRecoveryState>(state =>
            {
                state.ToTable("PasswordRecoveryStates");
                state.HasKey(r => r.UserId);
                state.HasIndex(r => r.ChallengeId).IsUnique();
                state.Property(r => r.ProtectedOtpHash).HasMaxLength(2048);
                state.Property(r => r.Salt).HasMaxLength(32);
                state.Property(r => r.SecurityStampHash).HasMaxLength(64).IsUnicode(false);
                state.Property(r => r.GrantHash).HasMaxLength(64).IsUnicode(false);
                state.HasOne<ApplicationUser>().WithOne().HasForeignKey<PasswordRecoveryState>(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<GoogleAuthenticationAttempt>(attempt =>
            {
                attempt.ToTable("GoogleAuthenticationAttempts");
                attempt.Property(r => r.NonceHash).HasMaxLength(64).IsUnicode(false);
                attempt.Property(r => r.BrowserHash).HasMaxLength(64).IsUnicode(false);
                attempt.Property(r => r.SecurityStampHash).HasMaxLength(64).IsUnicode(false);
                attempt.Property(r => r.Purpose).HasMaxLength(16);
                attempt.Property(r => r.SessionId).HasMaxLength(36);
                attempt.Property(r => r.UserId).HasMaxLength(450);
                attempt.HasIndex(r => r.ExpiresAt);
                attempt.HasOne<ApplicationUser>().WithMany().HasForeignKey(r => r.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<EmailVerificationState>(state =>
            {
                state.ToTable("EmailVerificationStates", table => table.HasCheckConstraint("CK_EmailVerificationStates_Singleton", "[Id] = 1"));
                state.Property(s => s.Id).ValueGeneratedNever();
                state.HasData(new EmailVerificationState { Id = 1 });
            });
            builder.Entity<AccountEmailThrottle>(throttle =>
            {
                throttle.ToTable("AccountEmailThrottles");
                throttle.HasKey(t => new { t.UserId, t.Purpose });
                throttle.Property(t => t.UserId).HasMaxLength(450);
                throttle.Property(t => t.Purpose).HasMaxLength(32);
                throttle.HasOne<ApplicationUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());
            builder.ConfigureFinancialFoundation();
            builder.Entity<BrowserSession>(session =>
            {
                session.ToTable("BrowserSessions");
                session.Property(s => s.UserId).HasMaxLength(450);
                session.Property(s => s.SecurityStamp).HasMaxLength(128);
                session.HasOne<ApplicationUser>().WithMany().HasForeignKey(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
                session.HasIndex(s => new { s.UserId, s.ExpiresAt });
            });
            builder.Entity<BrowserRefreshToken>(token =>
            {
                token.ToTable("BrowserRefreshTokens");
                token.HasKey(t => t.Hash);
                token.Property(t => t.Hash).HasMaxLength(64).IsUnicode(false);
                token.HasOne(t => t.Session).WithMany().HasForeignKey(t => t.SessionId).OnDelete(DeleteBehavior.Cascade);
            });
            builder.Entity<BranchWebsite>().HasOne(w => w.Hotel).WithOne().HasForeignKey<BranchWebsite>(w => w.HotelId);
            builder.Entity<HotelMessage>().HasIndex(m => new { m.HotelId, m.ReceivedAt });
            builder.Entity<HotelMessageReply>().HasOne(r => r.HotelMessage).WithMany(m => m.Replies).HasForeignKey(r => r.HotelMessageId);
            builder.Entity<Country>().Property(c => c.Name).HasMaxLength(100);
            builder.Entity<Country>().Property(c => c.ShortName).HasMaxLength(10);
            builder.Entity<Hotel>().Property(h => h.Name).HasMaxLength(100);
            builder.Entity<Hotel>().Property(h => h.Address).HasMaxLength(150);
            builder.Entity<ApiKey>().HasIndex(k => k.Key).IsUnique();
            builder.Entity<Hotel>().HasIndex(h => new { h.CountryId, h.Name }).IsUnique();
            builder.Entity<Hotel>().ToTable(t => t.HasCheckConstraint(
                "CK_Hotels_DefaultBranchMustBeActive", "[IsDefaultBranch] = 0 OR [IsActive] = 1"));
            builder.Entity<Hotel>().HasIndex(h => h.IsDefaultBranch).IsUnique()
                .HasFilter("[IsDefaultBranch] = 1 AND [IsActive] = 1")
                .HasDatabaseName("IX_Hotels_ActiveDefaultBranch");

            builder.Entity<Country>()
                .HasIndex(e => e.Name)
                .IsUnique()
                .HasDatabaseName("IX_Countries_Name");


            builder.Entity<Country>()
               .HasIndex(e => e.ShortName)
               .HasDatabaseName("IX_Countries_ShortName");

            builder.Entity<Hotel>()
               .HasIndex(e => e.Name)
               .HasDatabaseName("IX_Hotels_Name");

            builder.Entity<Hotel>()
               .HasIndex(e => e.CountryId)
               .HasDatabaseName("IX_Hotels_CountryId");

            builder.Entity<Hotel>()
               .HasIndex(e => new {e.CountryId, e.Rating})
               .HasDatabaseName("IX_Hotels_CountryId_Rating");


        }


    }
}
