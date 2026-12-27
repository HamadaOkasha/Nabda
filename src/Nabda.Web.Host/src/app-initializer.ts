import { Injectable, Injector } from '@angular/core';
import { PlatformLocation, registerLocaleData } from '@angular/common';
import { HttpClient } from '@angular/common/http';
import * as moment from 'moment-timezone';
import { filter as _filter, merge as _merge } from 'lodash-es';
import { AppConsts } from '@shared/AppConsts';
import { applyLanguageDirection, rememberLanguage } from '@shared/helpers/LanguageDirection';
import { AppSessionService } from '@shared/session/app-session.service';
import { environment } from './environments/environment';
import {
    AccountServiceProxy,
    IsTenantAvailableInput,
    IsTenantAvailableOutput,
    TenantAvailabilityState,
} from '@shared/service-proxies/service-proxies';
import { SubdomainTenantResolver } from '@shared/multi-tenancy/tenant-resolvers/subdomain-tenant-resolver';
import { QueryStringTenantResolver } from '@shared/multi-tenancy/tenant-resolvers/query-string-tenant-resolver';

@Injectable({
    providedIn: 'root',
})
export class AppInitializer {
    constructor(
        private _injector: Injector,
        private _platformLocation: PlatformLocation,
        private _httpClient: HttpClient
    ) {}

    init(): () => Promise<boolean> {
        return () => {
            return new Promise<boolean>((resolve, reject) => {
                AppConsts.appBaseHref = this.getBaseHref();
                const appBaseUrl = this.getDocumentOrigin() + AppConsts.appBaseHref;
                // Without an answer (429, server down) say so and offer a retry, instead of an endless spinner
                const fail = (error: unknown) => {
                    this.showStartupError();
                    reject(error);
                };

                this.getApplicationConfig(appBaseUrl, fail, () => {
                    this.getUserConfiguration(fail, () => {
                        abp.event.trigger('abp.dynamicScriptsInitialized');
                        // do not use constructor injection for AppSessionService
                        const appSessionService = this._injector.get(AppSessionService);
                        // catch, not a second argument: a throw inside then must reach fail too
                        appSessionService
                            .init()
                            .then((result) => {
                                if (this.shouldLoadLocale()) {
                                    const angularLocale = this.convertAbpLocaleToAngularLocale(
                                        abp.localization.currentLanguage.name
                                    );
                                    import(`../node_modules/@angular/common/locales/${angularLocale}.js`)
                                        .then((module) => {
                                            registerLocaleData(module.default);
                                            resolve(result);
                                        })
                                        .catch(fail);
                                } else {
                                    resolve(result);
                                }
                            })
                            .catch(fail);
                    });
                });
            });
        };
    }

    /** The localization texts may not have arrived, so both languages are written here. */
    private showStartupError(): void {
        const isArabic = document.documentElement.lang !== 'en';

        const message = document.createElement('p');
        message.textContent = isArabic
            ? 'تعذّر تحميل التطبيق. يرجى المحاولة مرة أخرى بعد قليل.'
            : 'The application could not be loaded. Please try again in a moment.';

        const retry = document.createElement('button');
        retry.className = 'btn btn-primary';
        retry.textContent = isArabic ? 'إعادة المحاولة' : 'Try again';
        retry.onclick = () => location.reload();

        const box = document.createElement('div');
        box.className = 'startup-error text-center p-5';
        box.setAttribute('role', 'alert');
        box.append(message, retry);
        // Takes the splash away
        document.querySelector('.app-splash')?.remove();
        document.body.append(box);
    }

    private getBaseHref(): string {
        const baseUrl = this._platformLocation.getBaseHrefFromDOM();
        if (baseUrl) {
            return baseUrl;
        }

        return '/';
    }

    private getDocumentOrigin(): string {
        if (!document.location.origin) {
            const port = document.location.port ? ':' + document.location.port : '';
            return document.location.protocol + '//' + document.location.hostname + port;
        }

        return document.location.origin;
    }

    private shouldLoadLocale(): boolean {
        return abp.localization.currentLanguage.name && abp.localization.currentLanguage.name !== 'en-US';
    }

    private convertAbpLocaleToAngularLocale(locale: string): string {
        if (!AppConsts.localeMappings) {
            return locale;
        }

        const localeMapings = _filter(AppConsts.localeMappings, { from: locale });
        if (localeMapings && localeMapings.length) {
            return localeMapings[0]['to'];
        }

        return locale;
    }

    private getCurrentClockProvider(currentProviderName: string): abp.timing.IClockProvider {
        if (currentProviderName === 'unspecifiedClockProvider') {
            return abp.timing.unspecifiedClockProvider;
        }

        if (currentProviderName === 'utcClockProvider') {
            return abp.timing.utcClockProvider;
        }

        return abp.timing.localClockProvider;
    }

    private getUserConfiguration(fail: (error: unknown) => void, callback: () => void): void {
        const cookieLangValue = abp.utils.getCookieValue('Abp.Localization.CultureName');
        const token = abp.auth.getToken();

        const requestHeaders = {
            'Abp-TenantId': `${abp.multiTenancy.getTenantIdCookie()}`,
            '.AspNetCore.Culture': `c=${cookieLangValue}|uic=${cookieLangValue}`,
        };

        if (token) {
            requestHeaders['Authorization'] = `Bearer ${token}`;
        }

        this._httpClient
            .get<any>(`${AppConsts.remoteServiceBaseUrl}/AbpUserConfiguration/GetAll`, {
                headers: requestHeaders,
            })
            .subscribe({
                error: fail,
                next: (response) => {
                    const result = response.result;

                    _merge(abp, result);

                    abp.clock.provider = this.getCurrentClockProvider(result.clock.provider);

                    const language = abp.localization.currentLanguage.name;
                    applyLanguageDirection(language);
                    // Keeps the next first paint right, also when the language comes from the user's saved setting
                    rememberLanguage(language);

                    // Western digits (0-9) in Arabic too
                    moment.updateLocale('ar', { postformat: (text: string) => text });
                    moment.locale(language);

                    if (abp.clock.provider.supportsMultipleTimezone) {
                        moment.tz.setDefault(abp.timing.timeZoneInfo.iana.timeZoneId);
                    }

                    callback();
                },
            });
    }

    private getApplicationConfig(appRootUrl: string, fail: (error: unknown) => void, callback: () => void) {
        this._httpClient
            .get<any>(`${appRootUrl}assets/${environment.appConfig}`, {
                headers: {
                    'Abp-TenantId': `${abp.multiTenancy.getTenantIdCookie()}`,
                },
            })
            .subscribe({
                error: fail,
                next: (response) => {
                    AppConsts.appBaseUrl = response.appBaseUrl;
                    AppConsts.remoteServiceBaseUrl = response.remoteServiceBaseUrl;
                    AppConsts.localeMappings = response.localeMappings;

                    // Find tenant from subdomain
                    let tenancyName = this.resolveTenancyName(response.appBaseUrl);

                    if (tenancyName == null) {
                        callback();
                    } else {
                        this.ConfigureTenantIdCookie(tenancyName, fail, callback);
                    }
                },
            });
    }

    private ConfigureTenantIdCookie(tenancyName: string, fail: (error: unknown) => void, callback: () => void) {
        let accountServiceProxy: AccountServiceProxy = this._injector.get(AccountServiceProxy);
        let input = new IsTenantAvailableInput();
        input.tenancyName = tenancyName;

        accountServiceProxy.isTenantAvailable(input).subscribe({
            error: fail,
            next: (result: IsTenantAvailableOutput) => {
                if (result.state === TenantAvailabilityState._1) {
                    // Available
                    abp.multiTenancy.setTenantIdCookie(result.tenantId);
                }

                callback();
            },
        });
    }

    private resolveTenancyName(appBaseUrl): string | null {
        let subdomainTenantResolver = new SubdomainTenantResolver();
        let tenancyName = subdomainTenantResolver.resolve(appBaseUrl);
        if (tenancyName) {
            return tenancyName;
        }

        let queryStirngTenantResolver = new QueryStringTenantResolver();
        tenancyName = queryStirngTenantResolver.resolve(appBaseUrl);
        if (tenancyName) {
            return tenancyName;
        }

        // add other tenancy resolvers here, ex: CookieTenantResolver, QueryStringTenantResolver etc...

        return null;
    }
}
