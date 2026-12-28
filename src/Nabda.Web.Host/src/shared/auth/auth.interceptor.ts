import {
    HttpErrorResponse,
    HttpEvent,
    HttpHandler,
    HttpInterceptor,
    HttpRequest,
    HttpResponse,
} from '@angular/common/http';
import { Injectable } from '@angular/core';
import { EMPTY, Observable, from, throwError } from 'rxjs';
import { catchError, switchMap, tap } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';
import { AuthSessionService } from './auth-session.service';

/** What the offline copy of the day contains. */
const CLINIC_WORK =
    /\/api\/services\/app\/(Queue|Appointment|AppointmentPayment|FollowUp|MedicalRecord|MedicalVisit)\//;

/**
 * Sends cookies to the logins only, and repeats a request once when its access token had expired.
 * Comes after AbpHttpInterceptor, so that ABP sees a 401 only if the repeat fails too.
 */
@Injectable()
export class AuthInterceptor implements HttpInterceptor {
    constructor(private _session: AuthSessionService) {}

    intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
        if (request.url.startsWith(`${AppConsts.remoteServiceBaseUrl}/api/TokenAuth/`)) {
            return next.handle(request.clone({ withCredentials: true }));
        }

        const sentToken = this._session.accessToken;

        return next.handle(request).pipe(
            tap((event) => {
                if (event instanceof HttpResponse && request.method !== 'GET' && CLINIC_WORK.test(request.url)) {
                    abp.event.trigger('nabda.clinicChanged');
                }
            }),
            catchError((error: HttpErrorResponse) => {
                // A page says itself that it could not load
                if (error.status === 0 && request.method !== 'GET') {
                    return this.explain(error);
                }
                if (error.status !== 401 || !sentToken) {
                    return throwError(() => error);
                }

                // A request that was still on its way when the token was replaced only needs the new one
                const signedIn =
                    this._session.accessToken === sentToken
                        ? from(this._session.refresh()).pipe(catchError((failure) => this.explain(failure)))
                        : from(Promise.resolve(true));

                return signedIn.pipe(
                    switchMap((isSignedIn) => {
                        if (!isSignedIn) {
                            this._session.end();
                            return EMPTY;
                        }

                        const authorization = `Bearer ${this._session.accessToken}`;
                        return next.handle(request.clone({ setHeaders: { Authorization: authorization } }));
                    })
                );
            })
        );
    }

    /** Nothing else says why the request did nothing: ABP shows no message for an answer it cannot read. */
    private explain(failure: HttpErrorResponse): Observable<never> {
        const key = failure.status === 429 ? 'TooManyRequests' : 'ServerNotAnswering';
        abp.message.error(abp.localization.localize(key, AppConsts.localization.defaultLocalizationSourceName));
        return throwError(() => failure);
    }
}
