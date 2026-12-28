using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;
using Nabda.Localization;
using System.ComponentModel.DataAnnotations;

namespace Nabda.Validation
{
    /// <summary>
    /// ABP returns the messages of MVC model validation as they are, so they are localized here.
    /// Attributes that bring their own message are left alone.
    /// </summary>
    public class LocalizedValidationMetadataProvider : IValidationMetadataProvider
    {
        // Unlike the others, EmailAddressAttribute has a message even when none was given
        private static readonly string DefaultEmailMessage = new EmailAddressAttribute().ErrorMessage;

        /// <inheritdoc />
        public void CreateValidationMetadata(ValidationMetadataProviderContext context)
        {
            foreach (var item in context.ValidationMetadata.ValidatorMetadata)
            {
                var attribute = item as ValidationAttribute;
                if (attribute == null || attribute.ErrorMessageResourceName != null)
                {
                    continue;
                }

                if (attribute.ErrorMessage != null &&
                    !(attribute is EmailAddressAttribute && attribute.ErrorMessage == DefaultEmailMessage))
                {
                    continue;
                }

                var name = GetTextName(attribute);
                if (name == null)
                {
                    continue;
                }

                attribute.ErrorMessage = null;
                attribute.ErrorMessageResourceType = typeof(ValidationTexts);
                attribute.ErrorMessageResourceName = name;
            }
        }

        private static string GetTextName(ValidationAttribute attribute)
        {
            switch (attribute)
            {
                case RequiredAttribute _:
                    return nameof(ValidationTexts.Required);
                case EmailAddressAttribute _:
                    return nameof(ValidationTexts.InvalidEmailAddress);
                case RegularExpressionAttribute _:
                    return nameof(ValidationTexts.InvalidPattern);
                case StringLengthAttribute length:
                    return length.MinimumLength > 0 ? nameof(ValidationTexts.Length) : nameof(ValidationTexts.MaxLength);
                case MaxLengthAttribute _:
                    return nameof(ValidationTexts.MaxLength);
                case MinLengthAttribute _:
                    return nameof(ValidationTexts.MinLength);
                case RangeAttribute _:
                    return nameof(ValidationTexts.Range);
                default:
                    return null;
            }
        }
    }
}
