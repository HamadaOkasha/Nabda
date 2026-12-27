using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Nabda.Doctors.Dto;
using Nabda.Dto;
using System.Threading.Tasks;

namespace Nabda.Doctors;

public interface IDoctorReviewAppService : IApplicationService
{
    /// <summary>What waits, longest first.</summary>
    Task<PagedResultDto<DoctorReviewItemDto>> GetWaitingAsync(PagedRequestDto input);

    /// <param name="input">The application's ID.</param>
    Task<DoctorReviewDto> GetAsync(EntityDto input);

    Task AcceptApplicationAsync(AcceptApplicationInput input);

    Task RejectApplicationAsync(RejectApplicationInput input);

    Task AcceptDocumentAsync(EntityDto<long> input);

    Task RejectDocumentAsync(RejectDocumentInput input);

    Task AcceptProfileChangeAsync(AcceptReviewInput input);

    Task RejectProfileChangeAsync(RejectReviewInput input);
}
