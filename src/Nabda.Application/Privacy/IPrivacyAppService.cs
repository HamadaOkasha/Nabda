using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Privacy.Dto;
using System.Threading.Tasks;

namespace Nabda.Privacy;

public interface IPrivacyAppService : IApplicationService
{
    Task<PagedResultDto<PersonalDataRequestDto>> GetRequestsAsync(GetPersonalDataRequestsInput input);

    Task CreateRequestAsync(CreatePersonalDataRequestInput input);

    Task CloseRequestAsync(ClosePersonalDataRequestInput input);

    Task<PagedResultDto<DataBreachDto>> GetBreachesAsync(GetDataBreachesInput input);

    Task SaveBreachAsync(SaveDataBreachInput input);
}
