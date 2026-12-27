import { Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { tap } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';
import { UrlHelper } from '@shared/helpers/UrlHelper';
import {
    LoginResultModel,
    PortalLoginModel,
    SelectClinicModel,
    TokenAuthServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { AuthSessionService } from './auth-session.service';

@Injectable()
export class AppAuthService {
    constructor(
        private _tokenAuthService: TokenAuthServiceProxy,
        private _session: AuthSessionService
    ) {}

    /** Signs in, unless the password fits several accounts and one of them has to be chosen first. */
    login(model: PortalLoginModel): Observable<LoginResultModel> {
        return this._tokenAuthService.portalLogin(model).pipe(tap((result) => this.enter(result)));
    }

    selectClinic(model: SelectClinicModel): Observable<LoginResultModel> {
        return this._tokenAuthService.selectClinic(model).pipe(tap((result) => this.enter(result)));
    }

    logout(): void {
        this._session.logout().catch(() => {
            abp.message.error(
                abp.localization.localize('LogoutFailed', AppConsts.localization.defaultLocalizationSourceName)
            );
        });
    }

    /** The application starts over, and gets its access token with the refresh cookie the login has set. */
    private enter(result: LoginResultModel): void {
        if (result.requiresClinicChoice) {
            return;
        }

        const initialUrl = UrlHelper.initialUrl;
        const askedForPage = /\/app(\/|$)/.test(new URL(initialUrl).pathname);
        location.href = askedForPage ? initialUrl : AppConsts.homeUrl;
    }
}
