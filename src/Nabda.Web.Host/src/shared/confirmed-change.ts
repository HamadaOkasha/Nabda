import { inject, Injectable } from '@angular/core';
import { EMPTY, Observable, of } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { LocalizationService, MessageService } from 'abp-ng2-module';
import { AppConsts } from '@shared/AppConsts';
import { ChangeResult } from '@shared/service-proxies/service-proxies';

/**
 * A change that touches coming appointments is saved only after the user has seen how many.
 * Emits once when it was saved, and completes without a value if the user said no.
 */
@Injectable({ providedIn: 'root' })
export class ConfirmedChange {
    private readonly message = inject(MessageService);
    private readonly localization = inject(LocalizationService);

    save(change: (confirmedCount: number) => Observable<ChangeResult>, confirmedCount = 0): Observable<void> {
        return change(confirmedCount).pipe(
            switchMap((result) => {
                if (result.saved) {
                    return of(undefined);
                }
                const count = result.affectedAppointmentIds.length;
                // Asked again if another appointment was booked meanwhile
                return this.ask(count).pipe(switchMap((isSure) => (isSure ? this.save(change, count) : EMPTY)));
            })
        );
    }

    private ask(count: number): Observable<boolean> {
        const text = this.localization.localize(
            'AppointmentsAffectedQuestion',
            AppConsts.localization.defaultLocalizationSourceName
        );
        return new Observable((answer) => {
            this.message.confirm(abp.utils.formatString(text, count), undefined, (isSure: boolean) => {
                answer.next(isSure);
                answer.complete();
            });
        });
    }
}
