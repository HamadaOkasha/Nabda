using Abp.Configuration.Startup;
using Abp.Domain.Uow;
using Microsoft.Data.SqlClient;

namespace Nabda.SqlTests;

/// <summary>Lets a test use a connection pool of another size. The tests of this project run one after the other.</summary>
public class TestConnectionStringResolver : DefaultConnectionStringResolver
{
    public static int? MaxPoolSize { get; set; }

    public TestConnectionStringResolver(IAbpStartupConfiguration configuration)
        : base(configuration)
    {
    }

    public override string GetNameOrConnectionString(ConnectionStringResolveArgs args)
    {
        var connectionString = base.GetNameOrConnectionString(args);

        return MaxPoolSize == null
            ? connectionString
            : new SqlConnectionStringBuilder(connectionString) { MaxPoolSize = MaxPoolSize.Value }.ConnectionString;
    }
}
