import { Injectable } from '@angular/core';
import { HttpResponse } from '@angular/common/http';
import { AbpHttpConfigurationService } from 'abp-ng2-module';
import { AppConsts } from '@shared/AppConsts';
import { serverErrors, ServerValidationError } from '@shared/forms/server-errors';

/**
 * Shows validation errors under their fields, says what ABP has only in English in the user's language, and adds
 * messages for answers without an ABP body: 429 from the rate limiter, and 5xx when the API is not running.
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
            return super.showError(this.translate(error));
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
        const source = AppConsts.localization.defaultLocalizationSourceName;
        // The API sends an ABP body with its own errors, so this is a proxy that could not reach it
        if (response.status >= 500) {
            abp.message.error(abp.localization.localize('ServerNotAnswering', source));
            return;
        }
        if (response.status !== 429) {
            super.handleNonAbpErrorResponse(response);
            return;
        }

        const seconds = Number(response.headers.get('Retry-After'));
        const message =
            seconds > 0
                ? abp.utils.formatString(abp.localization.localize('TooManyRequestsRetryAfter', source), seconds)
                : abp.localization.localize('TooManyRequests', source);

        abp.message.error(message);
    }

    /** ABP writes its own messages in English. Read here, as the texts are not loaded yet when this service is made. */
    private translate(error: any): any {
        const text = (key: string) => abp.localization.abpWeb(key);
        switch (error) {
            case this.defaultError401:
                return { message: text('DefaultError401'), details: text('DefaultErrorDetail401') };
            case this.defaultError403:
                return { message: text('DefaultError403'), details: text('DefaultErrorDetail403') };
            case this.defaultError404:
                return { message: text('DefaultError404'), details: text('DefaultErrorDetail404') };
            case this.defaultError:
                // Its details only say that there are none
                return { message: text('DefaultError') };
            default:
                return error.message ? error : { ...error, message: text('DefaultError') };
        }
    }
}
