using Nabda.Configuration.Dto;
using System.Threading.Tasks;

namespace Nabda.Configuration;

public interface IConfigurationAppService
{
    Task ChangeUiTheme(ChangeUiThemeInput input);
}
