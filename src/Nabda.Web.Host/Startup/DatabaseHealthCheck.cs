using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Nabda.EntityFrameworkCore;
using System.Threading;
using System.Threading.Tasks;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// Healthy when the host database answers.
    /// </summary>
    public class DatabaseHealthCheck : IHealthCheck
    {
        private readonly DbContextOptions<NabdaDbContext> _options;

        public DatabaseHealthCheck(IConfiguration configuration)
        {
            var builder = new DbContextOptionsBuilder<NabdaDbContext>();
            NabdaDbContextConfigurer.Configure(builder, configuration[NabdaConsts.ConnectionStringKey]);
            _options = builder.Options;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default(CancellationToken))
        {
            using (var dbContext = new NabdaDbContext(_options))
            {
                return await dbContext.Database.CanConnectAsync(cancellationToken)
                    ? HealthCheckResult.Healthy()
                    : HealthCheckResult.Unhealthy();
            }
        }
    }
}
