using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoName_Hotel.Application.DTO.BookingsDto;
using NoName_Hotel.Infrastructure.Data;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class BookingSqlServerTests
{
    private static DateOnly Day => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
    private const string Route = "/api/v1/branches/1/bookings";
    private static CreateBookingDto Request() => new(1, Day, Day.AddDays(2), 2, Adults: 2, Children: 0, RoomIds: [1], RequestId: Guid.NewGuid(), ExpectedTotal: 200m);

    [Fact]
    public async Task Concurrent_SQL_retries_and_host_restart_return_one_durable_booking()
    {
        var connection = SqlTestDatabase.NewConnection();
        var input = Request();
        int id;
        using (var app = new TestApplication(healthChecksUiEnabled: false, sqlConnection: connection))
        {
            await app.SeedAsync();
            var clients = Enumerable.Range(0, 4).Select(_ => app.AuthenticatedClient()).ToArray();
            try
            {
                var results = await Task.WhenAll(clients.Select(async client =>
                    await (await client.PostAsJsonAsync(Route, input)).ReadSuccessAsync<GetBookingDto>()));
                id = results[0].Id;
                Assert.All(results, booking => { Assert.Equal(id, booking.Id); Assert.Equal("Pending", booking.Status); });
                using var scope = app.Services.CreateScope();
                Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Bookings.CountAsync());
            }
            finally { foreach (var client in clients) client.Dispose(); }
        }
        using var restarted = new TestApplication(healthChecksUiEnabled: false, sqlConnection: connection);
        using var owner = restarted.AuthenticatedClient();
        var retry = await (await owner.PostAsJsonAsync(Route, input)).ReadSuccessAsync<GetBookingDto>();
        Assert.Equal(id, retry.Id);
        var lookup = await owner.GetFromJsonAsync<GetBookingDto>($"{Route}/requests/{input.RequestId}");
        Assert.Equal(id, lookup!.Id);
        await HttpAssertions.ProblemAsync(await owner.PostAsJsonAsync(Route, input with { Guests = 1, Adults = 1 }), HttpStatusCode.Conflict,
            "This request identifier was already used for different booking details.");
    }

    [Fact]
    public async Task Concurrent_SQL_edits_use_real_rowversions_and_reject_the_stale_writer()
    {
        using var app = new TestApplication(healthChecksUiEnabled: false, sqlConnection: SqlTestDatabase.NewConnection());
        await app.SeedAsync();
        using var owner = app.AuthenticatedClient();
        var booking = await (await owner.PostAsJsonAsync(Route, Request())).ReadSuccessAsync<GetBookingDto>();
        Assert.Equal(8, booking.RowVersion.Length);
        var change = new UpdateBookingDto(Day, Day.AddDays(3), 2, Adults: 2, Children: 0, RoomIds: [1], RowVersion: booking.RowVersion);
        using var second = app.AuthenticatedClient();
        var replies = await Task.WhenAll(owner.PutAsJsonAsync($"{Route}/{booking.Id}", change), second.PutAsJsonAsync($"{Route}/{booking.Id}", change with { Guests = 1, Adults = 1 }));
        try
        {
            var saved = await Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.OK).ReadSuccessAsync<GetBookingDto>();
            Assert.False(booking.RowVersion.SequenceEqual(saved.RowVersion));
            await HttpAssertions.ProblemAsync(Assert.Single(replies, reply => reply.StatusCode == HttpStatusCode.Conflict), HttpStatusCode.Conflict,
                "This reservation changed since you opened it. Review its latest details before saving again.");
            using var scope = app.Services.CreateScope();
            var stored = await scope.ServiceProvider.GetRequiredService<NoName_hotel_DbContext>().Bookings.SingleAsync();
            Assert.Equal(saved.Guests, stored.Guest);
            Assert.Equal(300m, stored.Totalprice);
            Assert.Equal(saved.RowVersion, stored.RowVersion);
        }
        finally { foreach (var reply in replies) reply.Dispose(); }
    }
}
