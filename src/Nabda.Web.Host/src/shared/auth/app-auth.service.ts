import { Injectable } from '@angular/core';
import { Observable, firstValueFrom, from } from 'rxjs';
import { tap } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';
import { UrlHelper } from '@shared/helpers/UrlHelper';
import {
    DoctorRegistrationServiceProxy,
    LoginResultModel,
    PortalLoginModel,
    RegisterDoctorInput,
    RegisterDoctorOutput,
    SelectClinicModel,
    TokenAuthServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { OfflineKeeper } from '@shared/offline/offline-keeper';
import { AuthSessionService } from './auth-session.service';

@Injectable()
export class AppAuthService {
    constructor(
        private _tokenAuthService: TokenAuthServiceProxy,
        private _registrationService: DoctorRegistrationServiceProxy,
        private _session: AuthSessionService,
        private _keeper: OfflineKeeper
    ) {}

    /** Signs in, unless the password fits several accounts and one of them has to be chosen first. */
    login(model: PortalLoginModel): Observable<LoginResultModel> {
        return this.signIn(() => this._tokenAuthService.portalLogin(model));
    }

    selectClinic(model: SelectClinicModel): Observable<LoginResultModel> {
        return this.signIn(() => this._tokenAuthService.selectClinic(model));
    }

    /** The new account is signed in at once. If that failed it still exists, and signs in as usual. */
    register(input: RegisterDoctorInput): Observable<RegisterDoctorOutput> {
        const request = () => firstValueFrom(this._registrationService.register(input));
        return from(this._session.exclusively(request)).pipe(
            tap(({ session }) => (location.href = session ? AppConsts.homeUrl : AppConsts.loginUrl))
        );
    }

    async logout(): Promise<void> {
        await this._keeper.leave();
        this._session.logout().catch(() => {
            abp.message.error(
                abp.localization.localize('LogoutFailed', AppConsts.localization.defaultLocalizationSourceName)
            );
        });
    }

    /** Waits for a refresh of another tab: its cookie must not replace the one of this login. */
    private signIn(request: () => Observable<LoginResultModel>): Observable<LoginResultModel> {
        return from(this._session.exclusively(() => firstValueFrom(request()))).pipe(
            tap((result) => this.enter(result))
        );
    }

    /** The application starts over, and gets its access token with the refresh cookie the login has set. */
    private enter(result: LoginResultModel): void {
        if (result.requiresClinicChoice) {
            return;
        }

        const initialUrl = UrlHelper.initialUrl;
        const askedForPage = /\/(app|offline)(\/|$)/.test(new URL(initialUrl).pathname);
        location.href = askedForPage ? initialUrl : AppConsts.homeUrl;
    }
}
