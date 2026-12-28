using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Medical.Dto;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>The files themselves are uploaded and downloaded through controllers.</summary>
public interface IMedicalAttachmentAppService : IApplicationService
{
    /// <param name="input">The ID of the patient.</param>
    /// <returns>The last first, without the removed ones.</returns>
    Task<ListResultDto<MedicalAttachmentDto>> GetAllAsync(EntityDto<long> input);

    /// <summary>Nobody can open it afterwards. Not a DELETE, whose reason would go into the address.</summary>
    Task DiscardAsync(DiscardMedicalAttachmentInput input);
}
