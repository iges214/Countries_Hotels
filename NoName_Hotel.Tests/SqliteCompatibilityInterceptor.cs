using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace NoName_Hotel.Tests;

// Preserve SQL Server constraint semantics in the existing SQLite API harness.
// All locking, migration and financial constraints are still tested on actual SQL Server.
internal sealed class SqliteCompatibilityInterceptor : DbConnectionInterceptor
{
    public static readonly SqliteCompatibilityInterceptor Instance = new();
    public static void Register(SqliteConnection connection) => connection.CreateFunction<string?, int?>("LEN", value => value?.TrimEnd(' ').Length, isDeterministic: true);
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData)
    { if (connection is SqliteConnection sqlite) Register(sqlite); }
    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    { ConnectionOpened(connection, eventData); return Task.CompletedTask; }
}
