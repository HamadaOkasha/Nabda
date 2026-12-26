using Nabda.Configuration;
using Nabda.Web;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using System;

namespace Nabda.EntityFrameworkCore;

/* This class is needed to run "dotnet ef ..." commands from command line on development. Not used anywhere else */
public class NabdaDbContextFactory : IDesignTimeDbContextFactory<NabdaDbContext>
{
    public NabdaDbContext CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<NabdaDbContext>();

        var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development";

        var configuration = AppConfigurations.Get(
            WebContentDirectoryFinder.CalculateContentRootFolder(),
            environmentName,
            addUserSecrets: environmentName == "Development"
        );

        NabdaDbContextConfigurer.Configure(builder, configuration.GetRequired(NabdaConsts.ConnectionStringKey));

        return new NabdaDbContext(builder.Options);
    }
}
