using Xunit;

namespace NoName_Hotel.Tests;

public sealed class SqlTestSafetyTests
{
    [Fact]
    public void SQL_fixtures_reject_connections_not_issued_by_the_test_factory()
    {
        var error = Assert.Throws<InvalidOperationException>(() => SqlTestDatabase.ValidateIssuedConnection(
            "Server=remote.invalid;Database=IGES_Tests_not_issued;Integrated Security=True"));
        Assert.Contains("never an application connection string", error.Message);
    }

    [Theory]
    [InlineData("remote.invalid")]
    [InlineData("localhost;Database=other")]
    public void SQL_factory_refuses_non_loopback_and_connection_string_inputs(string host)
    {
        var before = Environment.GetEnvironmentVariable("IGES_TEST_SQL_HOST");
        try
        {
            Environment.SetEnvironmentVariable("IGES_TEST_SQL_HOST", host);
            var error = Assert.Throws<InvalidOperationException>(() => SqlTestDatabase.NewConnection());
            Assert.Contains("refuse non-loopback", error.Message);
        }
        finally { Environment.SetEnvironmentVariable("IGES_TEST_SQL_HOST", before); }
    }
}
