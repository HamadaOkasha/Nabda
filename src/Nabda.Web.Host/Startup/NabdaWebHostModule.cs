using Abp.Modules;
using Abp.Reflection.Extensions;
using Abp.Threading.BackgroundWorkers;
using Nabda.Configuration;
using Nabda.Outbox;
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
                IocManager.Resolve<IBackgroundWorkerManager>().Add(IocManager.Resolve<OutboxWorker>());
            }
        }
    }
}
