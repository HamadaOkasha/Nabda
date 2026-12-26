import { Injectable } from '@angular/core';
import { HttpResponse } from '@angular/common/http';
import { AbpHttpConfigurationService } from 'abp-ng2-module';
import { AppConsts } from '@shared/AppConsts';

/**
 * Adds a message for 429, which the rate limiter returns without an ABP response body.
 */
@Injectable()
export class NabdaHttpConfigurationService extends AbpHttpConfigurationService {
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
