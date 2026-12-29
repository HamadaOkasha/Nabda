import { Injectable, Injector } from '@angular/core';
import { PlatformLocation, registerLocaleData } from '@angular/common';
import { HttpBackend, HttpClient } from '@angular/common/http';
import * as moment from 'moment-timezone';
import { merge as _merge } from 'lodash-es';
import { AppConsts } from '@shared/AppConsts';
import {
    applyLanguageDirection,
    choiceBeforeSignIn,
    forgetChoiceBeforeSignIn,
    rememberLanguage,
} from '@shared/helpers/LanguageDirection';
import { AppSessionService } from '@shared/session/app-session.service';
import { environment } from './environments/environment';
import { AuthSessionService } from '@shared/auth/auth-session.service';
import {
    canStartOffline,
    isOfflinePage,
    isUnreachable,
    loadSnapshot,
    saveSnapshot,
} from '@shared/offline/offline-boot';
import { OfflineDevice } from '@shared/offline/offline-device';

/** How long a browser that can work offline waits for the server before it does so. */
const PATIENCE = 15_000;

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
                const fail = async (error: unknown) => {
                    const canGoOffline = isUnreachable(error) && (await canStartOffline().catch(() => false));
                    if (canGoOffline && !isOfflinePage(AppConsts.appBaseHref)) {
                        location.replace(`${AppConsts.appBaseHref}offline`);
                        return;
                    }
                    this.showStartupError();
                    reject(error);
                };

                const loadUser = () =>
                    this.getUserConfiguration(fail, () => {
                        abp.event.trigger('abp.dynamicScriptsInitialized');
                        // do not use constructor injection for AppSessionService
                        const appSessionService = this._injector.get(AppSessionService);
                        // catch, not a second argument: a throw inside then must reach fail too
                        appSessionService
                            .init()
                            .then((result) => this.loadLocale().then(() => resolve(result)))
                            .catch(fail);
                    });

                this.getApplicationConfig(appBaseUrl, fail, () => {
                    // The bare address is for everyone. Doctors and receptionists start at /account/login
                    const website = AppConsts.publicHomeUrl;
                    if (website && location.pathname === AppConsts.appBaseHref) {
                        location.replace(website);
                        return;
                    }

                    const startOnline = () => {
                        // In the background: a device that was revoked deletes its data, whoever signs in
                        this._injector
                            .get(OfflineDevice)
                            .check()
                            .catch(() => {});
                        this.restoreSession(fail, () => this.saveLanguageChoice(loadUser));
                    };
                    if (!isOfflinePage(AppConsts.appBaseHref)) {
                        startOnline();
                        return;
                    }
                    this.startOffline().then((started) => (started ? resolve(true) : startOnline()), fail);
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

    /** With what was saved at the last start with internet. False if this browser was never set up for it. */
    private async startOffline(): Promise<boolean> {
        const snapshot = await loadSnapshot();
        if (!snapshot) {
            return false;
        }

        this.forgetOldLogin();
        this.applyConfiguration(snapshot);
        await this.loadLocale();
        return true;
    }

    /** English is built in. Only the two languages of Nabda: a file for each language of the world would be offline too. */
    private async loadLocale(): Promise<void> {
        if (abp.localization.currentLanguage.name === 'ar') {
            registerLocaleData((await import('@angular/common/locales/ar')).default);
        }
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

    /** A valid refresh cookie means the user is still signed in. */
    private restoreSession(fail: (error: unknown) => void, callback: () => void): void {
        this.forgetOldLogin();
        const refreshing = this._injector.get(AuthSessionService).refresh();
        refreshing.then(callback, fail);
        canStartOffline().then((canStart) => {
            if (canStart) {
                // A connection that hangs is as bad as none
                const giveUp = setTimeout(() => fail({ status: 0 }), PATIENCE);
                refreshing.finally(() => clearTimeout(giveUp)).catch(() => {});
            }
        }, console.warn);
    }

    private forgetOldLogin(): void {
        // The token is in memory only. Cookies of the old login are removed, and ABP reads the token from here
        abp.utils.deleteCookie(abp.auth.tokenCookieName, abp.appPath);
        abp.utils.deleteCookie(AppConsts.authorization.encryptedAuthTokenName, abp.appPath);
        abp.multiTenancy.setTenantIdCookie();

        const session = this._injector.get(AuthSessionService);
        abp.auth.getToken = () => session.accessToken;
    }

    /** A language chosen on the sign-in pages becomes the user's own. If that fails, the next start tries again. */
    private saveLanguageChoice(callback: () => void): void {
        const token = abp.auth.getToken();
        const languageName = choiceBeforeSignIn();
        if (!token || !languageName) {
            callback();
            return;
        }

        // No interceptors: they would show an error before the texts for it have arrived
        new HttpClient(this._injector.get(HttpBackend))
            .post(
                `${AppConsts.remoteServiceBaseUrl}/api/services/app/Profile/ChangeLanguage`,
                { languageName },
                { headers: { Authorization: `Bearer ${token}` } }
            )
            .subscribe({
                next: () => {
                    forgetChoiceBeforeSignIn();
                    callback();
                },
                error: callback,
            });
    }

    private getUserConfiguration(fail: (error: unknown) => void, callback: () => void): void {
        const cookieLangValue = abp.utils.getCookieValue('Abp.Localization.CultureName');
        const token = abp.auth.getToken();

        const requestHeaders = {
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
                    this.applyConfiguration(response.result);
                    saveSnapshot(response.result).catch(console.warn);
                    callback();
                },
            });
    }

    private applyConfiguration(result: any): void {
        _merge(abp, result);

        abp.clock.provider = this.getCurrentClockProvider(result.clock.provider);

        const language = abp.localization.currentLanguage.name;
        applyLanguageDirection(language);
        // Keeps the next first paint right, also when the language comes from the user's saved setting
        rememberLanguage(language);

        // Western digits (0-9) in Arabic too
        moment.updateLocale('ar', { postformat: (text: string) => text });
        moment.locale(language);

        // The server sends UTC. Everyone sees Egypt time, whatever the device is set to
        moment.tz.setDefault(AppConsts.timeZone);
    }

    private getApplicationConfig(appRootUrl: string, fail: (error: unknown) => void, callback: () => void) {
        const use = (addresses: any) => {
            AppConsts.appBaseUrl = addresses.appBaseUrl;
            AppConsts.publicSiteUrl = addresses.publicSiteUrl ?? '';
            AppConsts.remoteServiceBaseUrl = addresses.remoteServiceBaseUrl;

            callback();
        };
        this._httpClient.get<any>(`${appRootUrl}assets/${environment.appConfig}`).subscribe({
            error: (error) =>
                loadSnapshot().then((snapshot) => (snapshot?.addresses ? use(snapshot.addresses) : fail(error))),
            next: use,
        });
    }
}
