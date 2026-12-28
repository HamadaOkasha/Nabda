using Abp.EntityFrameworkCore.Extensions;
using Microsoft.EntityFrameworkCore;
using System.Data.Common;

namespace Nabda.EntityFrameworkCore;

public static class NabdaDbContextConfigurer
{
    public static void Configure(DbContextOptionsBuilder<NabdaDbContext> builder, string connectionString)
    {
        builder.UseSqlServer(connectionString);
        builder.AddAbpDbContextOptionsExtension(); // After the provider
    }

    public static void Configure(DbContextOptionsBuilder<NabdaDbContext> builder, DbConnection connection)
    {
        builder.UseSqlServer(connection);
        builder.AddAbpDbContextOptionsExtension(); // After the provider
    }
}
