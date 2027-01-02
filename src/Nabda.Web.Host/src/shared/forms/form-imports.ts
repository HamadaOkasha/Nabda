import { FormsModule, ReactiveFormsModule } from '@angular/forms';
import { AbpValidationSummaryComponent } from '../components/validation/abp-validation.summary.component';
import { EqualValidator } from '../directives/equal-validator.directive';
import { PasswordEyeDirective } from './password-eye.directive';
import { ValidSubmitDirective } from './valid-submit.directive';
import {
    ContactLinkValidator,
    DayValidator,
    EmailFormatValidator,
    MaxCharsValidator,
    MoneyValidator,
    NotBlankValidator,
    PhoneFormatValidator,
    WholeNumberValidator,
} from './validators';

// Exported too, or the compiler cannot import them through the @shared alias
export {
    ValidSubmitDirective,
    NotBlankValidator,
    DayValidator,
    MaxCharsValidator,
    MoneyValidator,
    EmailFormatValidator,
    PhoneFormatValidator,
    ContactLinkValidator,
    WholeNumberValidator,
    EqualValidator,
    AbpValidationSummaryComponent,
    PasswordEyeDirective,
};

/** Every component with a form imports this. `yarn check:forms` enforces the rules it relies on. */
export const FORM_IMPORTS = [
    FormsModule,
    ReactiveFormsModule,
    ValidSubmitDirective,
    NotBlankValidator,
    DayValidator,
    MaxCharsValidator,
    MoneyValidator,
    EmailFormatValidator,
    PhoneFormatValidator,
    ContactLinkValidator,
    WholeNumberValidator,
    EqualValidator,
    AbpValidationSummaryComponent,
    PasswordEyeDirective,
] as const;
