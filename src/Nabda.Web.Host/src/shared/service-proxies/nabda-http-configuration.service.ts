import { Injectable } from '@angular/core';
import { HttpResponse } from '@angular/common/http';
import { AbpHttpConfigurationService } from 'abp-ng2-module';
import { AppConsts } from '@shared/AppConsts';
import { serverErrors, ServerValidationError } from '@shared/forms/server-errors';

/**
 * Shows validation errors under their fields, and adds a message for 429,
 * which the rate limiter returns without an ABP response body.
 */
@Injectable()
export class NabdaHttpConfigurationService extends AbpHttpConfigurationService {
    /** ABP's default is the bare address, which is the public site. */
    handleTargetUrl(targetUrl: string): void {
        location.href = targetUrl && targetUrl !== '/' ? targetUrl : AppConsts.loginUrl;
    }

    /** ABP waits for a message with done(), which a SweetAlert promise does not have. */
    handleUnAuthorizedRequest(messagePromise: any, targetUrl: string): void {
        const leave = () => this.handleTargetUrl(targetUrl);
        if (messagePromise) {
            messagePromise.then(leave);
        } else {
            leave();
        }
    }

    // Runs twice for one response, as the interceptor is registered twice: keep it repeatable
    showError(error: any): any {
        const errors: ServerValidationError[] = error.validationErrors;
        if (!errors?.length || !serverErrors.active) {
            return super.showError(error);
        }

        const rest = serverErrors.active.showServerErrors(errors);
        if (!rest.length) {
            return undefined;
        }

        return super.showError(
            rest.length === errors.length
                ? error
                : { message: error.message, details: rest.map((e) => e.message).join('\n') }
        );
    }

    handleNonAbpErrorResponse(response: HttpResponse<any>): void {
        if (response.status !== 429) {
            super.handleNonAbpErrorResponse(response);
            return;
        }

        const source = AppConsts.localization.defaultLocalizationSourceName;
        const seconds = Number(response.headers.get('Retry-After'));
        const message =
            seconds > 0
                ? abp.utils.formatString(abp.localization.localize('TooManyRequestsRetryAfter', source), seconds)
                : abp.localization.localize('TooManyRequests', source);

        abp.message.error(message);
    }
}
