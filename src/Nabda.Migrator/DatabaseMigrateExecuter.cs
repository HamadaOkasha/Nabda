using Abp.Configuration.Startup;
using Abp.Data;
using Abp.Dependency;
using Abp.Domain.Uow;
using Abp.Extensions;
using Abp.MultiTenancy;
using Nabda.EntityFrameworkCore;
using Nabda.EntityFrameworkCore.Seed;
using System;
using System.Data.Common;

namespace Nabda.Migrator;

public class DatabaseMigrateExecuter : ITransientDependency
{
    private readonly Log _log;
    private readonly IAbpStartupConfiguration _configuration;
    private readonly AbpZeroDbMigrator _migrator;
    private readonly IConnectionStringResolver _connectionStringResolver;

    public DatabaseMigrateExecuter(
        AbpZeroDbMigrator migrator,
        Log log,
        IConnectionStringResolver connectionStringResolver,
        IAbpStartupConfiguration configuration)
    {
        _configuration = configuration;
        _log = log;

        _migrator = migrator;
        _connectionStringResolver = connectionStringResolver;
    }

    public bool Run(bool skipConnVerification)
    {
        var connStr = CensorConnectionString(_connectionStringResolver.GetNameOrConnectionString(new ConnectionStringResolveArgs(MultiTenancySides.Host)));
        if (connStr.IsNullOrWhiteSpace())
        {
            _log.Write("Configuration file should contain a connection string named 'Default'");
            return false;
        }

        _log.Write("Database: " + ConnectionStringHelper.GetConnectionString(connStr));
        if (!skipConnVerification)
        {
            _log.Write("Continue to migration for this database..? (Y/N): ");
            var command = Console.ReadLine();
            if (!command.IsIn("Y", "y"))
            {
                _log.Write("Migration canceled.");
                return false;
            }
        }

        _log.Write("Database migration started...");

        try
        {
            var initialAdminPassword = _configuration.Get<string>(NabdaConsts.InitialAdminPasswordKey);
            var initialAdminUserName = _configuration.Get<string>(NabdaConsts.InitialAdminUserNameKey);
            _migrator.CreateOrMigrateForHost(
                context => SeedHelper.SeedHostDb(context, initialAdminPassword, initialAdminUserName));
        }
        catch (Exception ex)
        {
            _log.Write("An error occured during migration of the database:");
            _log.Write(ex.ToString());
            _log.Write("Canceled migrations.");
            return false;
        }

        _log.Write("Database migration completed.");
        return true;
    }

    private static string CensorConnectionString(string connectionString)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        var keysToMask = new[] { "password", "pwd", "user id", "uid" };

        foreach (var key in keysToMask)
        {
            if (builder.ContainsKey(key))
            {
                builder[key] = "*****";
            }
        }

        return builder.ToString();
    }
}
