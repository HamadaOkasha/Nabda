using Abp.Application.Features;
using Abp.Localization;
using Abp.UI.Inputs;

namespace Nabda.Features;

public class NabdaFeatureProvider : FeatureProvider
{
    /// <summary>For a plan that does not say otherwise.</summary>
    public const int DefaultMaxBranches = 5;

    public override void SetFeatures(IFeatureDefinitionContext context)
    {
        context.Create(
            NabdaFeatures.MaxBranches,
            defaultValue: DefaultMaxBranches.ToString(),
            displayName: new LocalizableString("MaxBranches", NabdaConsts.LocalizationSourceName),
            inputType: new SingleLineStringInputType(new Abp.Runtime.Validation.NumericValueValidator(0, 20)));
    }
}
