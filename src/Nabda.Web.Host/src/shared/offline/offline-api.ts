import { HttpBackend, HttpClient, HttpErrorResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { firstValueFrom, TimeoutError } from 'rxjs';
import { timeout } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';
import { AuthSessionService } from '@shared/auth/auth-session.service';

const WAIT_SECONDS = 30;

/** Why a request brought nothing. */
export class OfflineApiError extends Error {
    constructor(
        /** Unreachable: try again later. SignedOut: someone has to sign in. Refused: the server said no. */
        readonly kind: 'unreachable' | 'signedOut' | 'refused',
        message = ''
    ) {
        super(message);
    }
}

/**
 * The requests of the offline mode. Not through the interceptors of the application: a lost connection is ordinary here,
 * and a session that has ended must not take the user away from what they are doing.
 */
@Injectable({ providedIn: 'root' })
export class OfflineApi {
    private readonly http = new HttpClient(inject(HttpBackend));
    private readonly session = inject(AuthSessionService);

    /** The user of the session, or null if nobody is signed in. */
    async signIn(): Promise<number | null> {
        try {
            const isSignedIn = !!this.session.accessToken || (await this.session.refresh());
            return isSignedIn ? this.session.userId : null;
        } catch {
            throw new OfflineApiError('unreachable');
        }
    }

    /** @throws OfflineApiError */
    async post<T>(action: string, body: object, isAnonymous = false): Promise<T> {
        if (!isAnonymous && !(await this.signIn())) {
            throw new OfflineApiError('signedOut');
        }
        try {
            return await this.send<T>(action, body, isAnonymous);
        } catch (error) {
            if (error instanceof OfflineApiError && error.kind === 'signedOut' && !isAnonymous) {
                // The access token had expired
                if (await this.session.refresh().catch(() => Promise.reject(new OfflineApiError('unreachable')))) {
                    return this.send<T>(action, body, isAnonymous);
                }
            }
            throw error;
        }
    }

    async getChallenge(): Promise<{ challenge: string; now: string }> {
        return this.send('OfflineDevice/GetChallenge', null, true);
    }

    private async send<T>(action: string, body: object | null, isAnonymous: boolean): Promise<T> {
        const language = abp.utils.getCookieValue('Abp.Localization.CultureName') || document.documentElement.lang;
        const headers: Record<string, string> = { '.AspNetCore.Culture': `c=${language}|uic=${language}` };
        if (!isAnonymous) {
            headers['Authorization'] = `Bearer ${this.session.accessToken}`;
        }
        const url = `${AppConsts.remoteServiceBaseUrl}/api/services/app/${action}`;
        const request = body
            ? this.http.post<{ result: T }>(url, body, { headers })
            : this.http.get<{ result: T }>(url, { headers });
        try {
            return (await firstValueFrom(request.pipe(timeout(WAIT_SECONDS * 1000)))).result;
        } catch (error) {
            throw this.explain(error);
        }
    }

    private explain(error: unknown): OfflineApiError {
        const { status, error: body } = error as HttpErrorResponse;
        if (error instanceof TimeoutError || [0, 429, 502, 503, 504].includes(status)) {
            return new OfflineApiError('unreachable');
        }
        return new OfflineApiError(status === 401 ? 'signedOut' : 'refused', body?.error?.message ?? '');
    }
}
