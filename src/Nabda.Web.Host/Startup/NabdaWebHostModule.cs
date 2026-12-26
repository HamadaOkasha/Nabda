using Abp.Modules;
using Abp.Reflection.Extensions;
using Nabda.Configuration;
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
    }
}
