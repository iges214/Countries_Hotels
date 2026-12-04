using Microsoft.Data.SqlClient;
using Xunit;

namespace NoName_Hotel.Tests;

// Only a local test server and a newly generated database are accepted. Never
// consult appsettings or a developer/production connection string.
internal static class SqlTestDatabase
{
    private static readonly HashSet<string> IssuedConnections = new(StringComparer.Ordinal);

    public static string NewConnection()
    {
        var database = "IGES_Tests_" + Guid.NewGuid().ToString("N");
        var host = Environment.GetEnvironmentVariable("IGES_TEST_SQL_HOST");
        SqlConnectionStringBuilder target;
        if (string.IsNullOrWhiteSpace(host))
        {
            if (!OperatingSystem.IsWindows())
                throw new InvalidOperationException("SQL tests require an isolated loopback SQL Server. Set IGES_TEST_SQL_HOST, IGES_TEST_SQL_PORT and IGES_TEST_SQL_PASSWORD; see docs/TESTING.md.");
            target = new() { DataSource = @"(localdb)\MSSQLLocalDB", IntegratedSecurity = true };
        }
        else
        {
            if (host is not ("127.0.0.1" or "localhost" or "::1"))
                throw new InvalidOperationException("SQL tests refuse non-loopback servers. Production and remote connection strings are never accepted.");
            var portText = Environment.GetEnvironmentVariable("IGES_TEST_SQL_PORT") ?? "1433";
            if (!int.TryParse(portText, out var port) || port is < 1 or > 65535)
                throw new InvalidOperationException("IGES_TEST_SQL_PORT must be a valid TCP port.");
            var password = Environment.GetEnvironmentVariable("IGES_TEST_SQL_PASSWORD");
            if (string.IsNullOrWhiteSpace(password))
                throw new InvalidOperationException("Set IGES_TEST_SQL_PASSWORD for the isolated SQL Server container. Do not use production credentials.");
            target = new() { DataSource = $"{host},{port}", UserID = "sa", Password = password };
        }
        target.InitialCatalog = database;
        target.TrustServerCertificate = true;
        target.ConnectTimeout = 15;
        target.ApplicationName = "IGES isolated automated tests";
        var connection = target.ConnectionString;
        lock (IssuedConnections) IssuedConnections.Add(connection);
        return connection;
    }

    public static void ValidateIssuedConnection(string connection)
    {
        lock (IssuedConnections)
            if (!IssuedConnections.Contains(connection))
                throw new InvalidOperationException("SQL fixtures accept only a fresh connection issued by SqlTestDatabase, never an application connection string.");
    }

    public static string Script(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "Sql", name));

    public static async Task RejectedAsync(Func<Task> action, int number, string message)
    {
        var error = await Assert.ThrowsAsync<SqlException>(action);
        Assert.Equal(number, error.Number);
        Assert.Contains(message, error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
