using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Threading.BackgroundWorkers;
using Nabda.Configuration;
using Nabda.Bookings;
using Nabda.Data;
using Nabda.Doctors;
using Nabda.FollowUps;
using Nabda.Outbox;
using Nabda.Subscriptions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;

namespace Nabda.Web.Host.Startup
{
    [DependsOn(
       typeof(NabdaWebCoreModule))]
    public class NabdaWebHostModule : AbpModule
    {
        private readonly IWebHostEnvironment _env;
        private readonly IConfigurationRoot _appConfiguration;

        public NabdaWebHostModule(IWebHostEnvironment env)
        {
            _env = env;
            _appConfiguration = env.GetAppConfiguration();
        }

        public override void Initialize()
        {
            IocManager.RegisterAssemblyByConvention(typeof(NabdaWebHostModule).GetAssembly());
        }

        public override void PostInitialize()
        {
            if (_appConfiguration.GetValue("App:OutboxWorkerEnabled", true))
            {
                var workers = IocManager.Resolve<IBackgroundWorkerManager>();
                workers.Add(IocManager.Resolve<OutboxWorker>());
                workers.Add(IocManager.Resolve<DocumentExpiryWorker>());
                workers.Add(IocManager.Resolve<AppointmentReminderWorker>());
                workers.Add(IocManager.Resolve<FollowUpReminderWorker>());
                workers.Add(IocManager.Resolve<SubscriptionReminderWorker>());
                workers.Add(IocManager.Resolve<OldRecordsWorker>());
            }
        }
    }
}
