using Microsoft.Data.SqlClient;
using Nabda.Configuration;
using Shouldly;
using Xunit;

namespace Nabda.Web.Host.Tests;

public class ConnectionPool_Tests
{
    [Theory]
    [InlineData("Server=a;Database=b;Trusted_Connection=True", 400)]
    [InlineData("Server=a;Database=b;Trusted_Connection=True; ", 400)]
    [InlineData("Server=a;Database=b;Max Pool Size=50;", 50)]
    [InlineData("Server=a;Database=b;max pool size=100", 100)]
    public void There_Should_Be_Room_Unless_The_Size_Is_Given(string given, int size)
    {
        var builder = new SqlConnectionStringBuilder(ConnectionPool.WithRoom(given));

        builder.MaxPoolSize.ShouldBe(size);
        builder.DataSource.ShouldBe("a");
        builder.InitialCatalog.ShouldBe("b");
    }

    [Fact]
    public void A_Name_Should_Stay()
    {
        ConnectionPool.WithRoom("Default").ShouldBe("Default");
    }
}
