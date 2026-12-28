using Abp.Application.Features;
using Abp.Domain.Services;
using Abp.UI;
using Nabda.Features;
using System.Threading.Tasks;

namespace Nabda.Medical;

/// <summary>
/// What the plan of the current clinic lets the doctor write. Reading never depends on it: a clinic that chose a smaller
/// plan keeps what it has.
/// </summary>
public class MedicalPlan : DomainService
{
    private readonly IFeatureChecker _features;

    public MedicalPlan(IFeatureChecker features)
    {
        _features = features;
        LocalizationSourceName = NabdaConsts.LocalizationSourceName;
    }

    public Task<bool> IncludesRecordsAsync() => _features.IsEnabledAsync(NabdaFeatures.MedicalRecords);

    public async Task<bool> IncludesAttachmentsAsync() =>
        await IncludesRecordsAsync() && await _features.IsEnabledAsync(NabdaFeatures.MedicalAttachments);

    public async Task RequireRecordsAsync()
    {
        if (!await IncludesRecordsAsync())
        {
            throw new UserFriendlyException(L("PlanWithoutMedicalRecords"));
        }
    }

    public async Task RequireAttachmentsAsync()
    {
        if (!await IncludesAttachmentsAsync())
        {
            throw new UserFriendlyException(L("PlanWithoutMedicalAttachments"));
        }
    }
}
