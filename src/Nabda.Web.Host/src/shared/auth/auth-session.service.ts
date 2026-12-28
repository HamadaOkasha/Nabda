import { HttpBackend, HttpClient, HttpErrorResponse } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { AppConsts } from '@shared/AppConsts';
import { LoginResultModel } from '@shared/service-proxies/service-proxies';

/** How long before the access token expires it is replaced. */
const REFRESH_AHEAD_SECONDS = 60;
const RETRY_AFTER_FAILURE_SECONDS = 15;
const SIGNED_OUT = 'signed-out';

/**
 * The portal session of this tab. The access token lives in memory only. The refresh token is a cookie that
 * scripts cannot read, which the browser shares between tabs, so only one tab at a time may use it.
 */
@Injectable({
    providedIn: 'root',
})
export class AuthSessionService {
    /** On the offline pages, which belong to whoever has unlocked them: they stay when a session ends or changes. */
    isIndependent = false;

    private _accessToken: string;
    private _encryptedAccessToken: string;
    private _userId: number;
    private _refreshing: Promise<boolean>;
    private _timer: ReturnType<typeof setTimeout>;
    private readonly _http: HttpClient;
    private readonly _tabs = new BroadcastChannel('nabda-session');

    constructor(backend: HttpBackend) {
        // No interceptors: a refused refresh is an ordinary answer here, not an error to show
        this._http = new HttpClient(backend);
        this._tabs.onmessage = (event) => {
            if (event.data === SIGNED_OUT) {
                this.end();
            }
        };
    }

    get accessToken(): string {
        return this._accessToken;
    }

    get userId(): number {
        return this._userId;
    }

    get encryptedAccessToken(): string {
        return this._encryptedAccessToken;
    }

    /** Takes over the token of a login or a refresh. */
    start(result: LoginResultModel): void {
        this._accessToken = result.accessToken;
        this._encryptedAccessToken = result.encryptedAccessToken;
        this._userId = result.userId;
        this.scheduleRefresh(result.expireInSeconds - REFRESH_AHEAD_SECONDS);
        abp.event.trigger('nabda.accessTokenChanged');
    }

    /**
     * Gets a new access token. Callers that arrive while one is on its way share it.
     * False means there is no session; an error means the server could not tell.
     */
    refresh(): Promise<boolean> {
        this._refreshing ??= this.exclusively(() => this.requestRefresh()).finally(() => (this._refreshing = null));
        return this._refreshing;
    }

    /** Ends the session on the server and in every open tab. */
    async logout(): Promise<void> {
        await this.exclusively(() => this.post('Logout'));
        this._tabs.postMessage(SIGNED_OUT);
        this.end();
    }

    /** Forgets the token and starts over, which lands on the login page. */
    end(): void {
        clearTimeout(this._timer);
        this._accessToken = this._encryptedAccessToken = this._userId = null;
        if (!this.isIndependent) {
            location.href = AppConsts.loginUrl;
        }
    }

    /**
     * One tab at a time, for everything that sets the cookie, so that the last answer is the last action.
     * Without locks two tabs may refresh together: the server gives each of them a new cookie.
     */
    exclusively<T>(work: () => Promise<T>): Promise<T> {
        return navigator.locks ? (navigator.locks.request('nabda-session', work) as Promise<T>) : work();
    }
    private async requestRefresh(): Promise<boolean> {
        try {
            const response = await this.post<{ result: LoginResultModel }>('Refresh');

            // Someone else signed in from another tab: nothing on this page belongs to them
            if (!this.isIndependent && this._userId && response.result.userId !== this._userId) {
                this.end();
                return new Promise<boolean>(() => {});
            }

            this.start(response.result);
            return true;
        } catch (error) {
            const status = (error as HttpErrorResponse).status;

            if (status === 401) {
                return false;
            }

            throw error;
        }
    }

    private scheduleRefresh(seconds: number): void {
        clearTimeout(this._timer);
        this._timer = setTimeout(
            () =>
                this.refresh().then(
                    (signedIn) => signedIn || this.end(),
                    () => this.scheduleRefresh(RETRY_AFTER_FAILURE_SECONDS)
                ),
            Math.max(seconds, 1) * 1000
        );
    }

    private post<T>(action: 'Refresh' | 'Logout'): Promise<T> {
        return firstValueFrom(
            this._http.post<T>(
                `${AppConsts.remoteServiceBaseUrl}/api/TokenAuth/${action}`,
                { client: 'portal' },
                { withCredentials: true, headers: { 'X-Nabda-Refresh': '1' } }
            )
        );
    }
}
