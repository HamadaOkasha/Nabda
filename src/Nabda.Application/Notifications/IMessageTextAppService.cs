using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Notifications.Dto;
using System.Threading.Tasks;

namespace Nabda.Notifications;

public interface IMessageTextAppService : IApplicationService
{
    Task<ListResultDto<MessageTextDto>> GetAllAsync();

    Task UpdateAsync(UpdateMessageTextInput input);

    Task ResetAsync(MessageTextInput input);
}
