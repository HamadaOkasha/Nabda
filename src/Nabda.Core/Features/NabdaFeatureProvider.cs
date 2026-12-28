using Abp.Application.Features;
using Abp.Localization;
using Abp.UI.Inputs;

namespace Nabda.Features;

public class NabdaFeatureProvider : FeatureProvider
{
    /// <summary>For a plan that does not say otherwise.</summary>
    public const int DefaultMaxBranches = 5;

    /// <inheritdoc cref="DefaultMaxBranches"/>
    public const int DefaultMaxReceptionists = 5;

    /// <inheritdoc cref="DefaultMaxBranches"/>
    public const int DefaultMaxMonthlyMessages = 1000;

    public override void SetFeatures(IFeatureDefinitionContext context)
    {
        context.Create(
            NabdaFeatures.MaxBranches,
            defaultValue: DefaultMaxBranches.ToString(),
            displayName: new LocalizableString("MaxBranches", NabdaConsts.LocalizationSourceName),
            inputType: new SingleLineStringInputType(new Abp.Runtime.Validation.NumericValueValidator(0, 20)));

        context.Create(
            NabdaFeatures.MaxReceptionists,
            defaultValue: DefaultMaxReceptionists.ToString(),
            displayName: new LocalizableString("MaxReceptionists", NabdaConsts.LocalizationSourceName),
            inputType: new SingleLineStringInputType(new Abp.Runtime.Validation.NumericValueValidator(0, 50)));

        context.Create(
            NabdaFeatures.MaxMonthlyMessages,
            defaultValue: DefaultMaxMonthlyMessages.ToString(),
            displayName: new LocalizableString("MaxMonthlyMessages", NabdaConsts.LocalizationSourceName),
            inputType: new SingleLineStringInputType(new Abp.Runtime.Validation.NumericValueValidator(0, 100000)));
    }
}
