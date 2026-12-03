using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.Contracts.AuthContracts;
using NoName_Hotel.Application.DTO.AuthDto;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Common.Results;
using NoName_Hotel.Domain.Entities.Models;
using NoName_Hotel.Infrastructure.Data;

namespace NoName_Hotel.Infrastructure.Repositories;

public sealed class EmailVerificationStore(NoName_hotel_DbContext db, TimeProvider clock,
    IOptions<EmailVerificationOptions> verification, IOptions<HotelMailLimits> limits, IServiceScopeFactory scopes) : IEmailVerificationStore
{
    public async Task<EmailVerificationStatus> StatusAsync(CancellationToken cancellationToken = default) =>
        Status(await db.Set<EmailVerificationState>().AsNoTracking().SingleAsync(cancellationToken));

    private static EmailVerificationStatus Status(EmailVerificationState state) =>
        new(state.ActivatedAt.HasValue, state.ActivatedAt, state.LegacyAccountsConfirmed);

    // All updated registration instances and the activation command lock the same row.
    // Registration commits BEFORE activation (legacy) or AFTER it (verification required).
    // The operator must still stop old binaries/direct database writers at cutover.
    private Task<T> LockedAsync<T>(Func<EmailVerificationState, Task<(T Value, bool Commit)>> action,
        CancellationToken cancellationToken) => db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
    {
        db.ChangeTracker.Clear();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var query = db.Database.IsSqlServer()
            ? db.Set<EmailVerificationState>().FromSqlRaw("SELECT * FROM [EmailVerificationStates] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = 1")
            : db.Set<EmailVerificationState>().Where(s => s.Id == 1);
        var state = await query.AsTracking().SingleAsync(cancellationToken);
        var result = await action(state);
        if (result.Commit)
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return result.Value;
    });

    public Task<Result<RegisteredUserDto>> RegisterAsync(Func<bool, Task<Result<RegisteredUserDto>>> create,
        CancellationToken cancellationToken = default) => LockedAsync(async state =>
    {
        var result = await create(state.ActivatedAt.HasValue);
        // Failed role assignment rolls back this new registration. No account is deleted.
        return (result, result.IsSuccess);
    }, cancellationToken);

    public Task<EmailVerificationStatus> ActivateAsync(CancellationToken cancellationToken = default) => LockedAsync(async state =>
    {
        if (state.ActivatedAt.HasValue) return (Status(state), false);
        // Deliberately bypass Identity updates: preserve security/concurrency stamps,
        // hashes, roles, identifiers, refresh sessions, and all related records.
        state.LegacyAccountsConfirmed = await db.Users.Where(u => !u.EmailConfirmed)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.EmailConfirmed, true), cancellationToken);
        state.ActivatedAt = clock.GetUtcNow().UtcDateTime;
        return (Status(state), true);
    }, cancellationToken);

    // Mail callers may hold tracked reply/account changes. Isolate quota transactions
    // so clearing/retrying this unit of work never detaches or commits caller entities.
    private async Task<T> InNewScopeAsync<T>(Func<EmailVerificationStore, Task<T>> action)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await action((EmailVerificationStore)scope.ServiceProvider.GetRequiredService<IEmailVerificationStore>());
    }

    public Task<bool> ReserveAccountEmailAsync(string userId, string purpose, CancellationToken cancellationToken = default) =>
        InNewScopeAsync(store => store.ReserveAccountCoreAsync(userId, purpose, cancellationToken));

    private Task<bool> ReserveAccountCoreAsync(string userId, string purpose, CancellationToken cancellationToken) =>
        LockedAsync(async _ =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var entry = await db.Set<AccountEmailThrottle>().AsTracking()
                .SingleOrDefaultAsync(t => t.UserId == userId && t.Purpose == purpose, cancellationToken);
            if (entry is null)
            {
                entry = new() { UserId = userId, Purpose = purpose, WindowStart = now };
                db.Add(entry);
            }
            if (entry.NextAllowedAt > now) return (false, false);
            if (entry.WindowStart.AddHours(1) <= now) { entry.WindowStart = now; entry.Attempts = 0; }
            if (entry.Attempts >= verification.Value.MaxEmailsPerHour) return (false, false);
            entry.Attempts++;
            entry.NextAllowedAt = now.AddSeconds(verification.Value.ResendCooldownSeconds);
            return (true, true);
        }, cancellationToken);

    public Task<bool> ReserveGlobalEmailAsync(CancellationToken cancellationToken = default) =>
        InNewScopeAsync(store => store.ReserveGlobalCoreAsync(cancellationToken));

    private Task<bool> ReserveGlobalCoreAsync(CancellationToken cancellationToken) => LockedAsync(state =>
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (state.DayStart != now.Date) { state.DayStart = now.Date; state.DailyAttempts = 0; }
        var month = new DateTime(now.Year, now.Month, 1);
        if (state.MonthStart != month) { state.MonthStart = month; state.MonthlyAttempts = 0; }
        if (state.NextSendAt > now || state.DailyAttempts >= limits.Value.DailyLimit || state.MonthlyAttempts >= limits.Value.MonthlyLimit)
            return Task.FromResult((false, false));
        state.DailyAttempts++;
        state.MonthlyAttempts++;
        state.NextSendAt = now.AddSeconds(limits.Value.MinimumIntervalSeconds);
        return Task.FromResult((true, true));
    }, cancellationToken);
}
