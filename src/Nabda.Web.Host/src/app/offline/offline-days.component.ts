import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { BsModalService } from 'ngx-bootstrap/modal';
import { OfflineSession } from '@shared/offline/offline-session';
import { OfflineWork } from '@shared/offline/offline-work';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppointmentStatus } from '@shared/service-proxies/service-proxies';
import { STATUS_BADGES } from '../appointments/appointment-status';
import { OfflineBookDialogComponent } from './offline-book-dialog.component';
import { isToday } from './offline-today.component';

/** The appointments of the next days, and booking one more. */
@Component({
    selector: 'app-offline-days',
    templateUrl: './offline-days.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [ClockPipe, DayPipe, LocalizePipe],
})
export class OfflineDaysComponent {
    readonly days = computed(() => {
        const view = this.work.view();
        const now = this.session.now();
        return (view?.sessions ?? [])
            .filter((session) => !isToday(session, now) && Date.parse(session.endUtc) > now)
            .map((session) => ({
                session,
                items: view.items
                    .filter((i) => i.scheduleSessionId === session.scheduleSessionId && i.sessionDate === session.date)
                    .sort((a, b) => (a.startUtc ?? '').localeCompare(b.startUtc ?? '')),
            }));
    });
    readonly canBook = computed(() => !!this.session.content()?.services);
    readonly hasPlaces = computed(() => !!this.work.view()?.places.length);
    readonly badges = STATUS_BADGES;
    readonly AppointmentStatus = AppointmentStatus;

    private readonly work = inject(OfflineWork);
    private readonly session = inject(OfflineSession);
    private readonly modals = inject(BsModalService);

    book(): void {
        this.modals.show(OfflineBookDialogComponent, { class: 'modal-lg', ignoreBackdropClick: true, keyboard: false });
    }
}
