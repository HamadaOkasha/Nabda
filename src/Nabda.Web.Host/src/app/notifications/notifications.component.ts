import { ChangeDetectionStrategy, Component, effect, inject, Injector } from '@angular/core';
import { Router } from '@angular/router';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { formatDay, formatTime } from '@shared/helpers/dates';
import { NoticesService } from '@shared/notices.service';
import { PagedPage } from '@shared/paged-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    GuidEntityDto,
    NoticeDto,
    NoticeDtoPagedResultDto,
    NoticeServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { AppointmentDialogs } from '../appointments/appointment-dialogs.service';
import { appointmentOf, pageOf } from './notice-target';

/** What patients did, what waits for platform staff, and what Nabda told the doctor. */
@Component({
    templateUrl: './notifications.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class NotificationsComponent extends PagedPage<NoticeDto> {
    readonly unread = inject(NoticesService).unread;

    private readonly service = inject(NoticeServiceProxy);
    private readonly notices = inject(NoticesService);
    private readonly appointments = inject(AppointmentDialogs);
    private readonly router = inject(Router);

    constructor(injector: Injector) {
        super(injector);
        const before = this.notices.arrivals();
        effect(() => {
            if (this.notices.arrivals() !== before) {
                this.reload();
            }
        });
    }

    detailsOf(notice: NoticeDto): string {
        const when = notice.date && formatDay(notice.date) + (notice.time ? ' ' + formatTime(notice.time) : '');
        return [notice.number, notice.doctor, notice.document, when].filter((part) => part).join(' · ');
    }

    /** What it is about opens either way: reading it matters more than the mark. */
    open(notice: NoticeDto): void {
        if (!notice.isRead) {
            this.service.markRead(new GuidEntityDto({ id: notice.id })).subscribe({
                next: () => {
                    this.notices.refresh();
                    this.reload();
                },
                error: () => {},
            });
        }

        const appointment = appointmentOf(notice);
        if (appointment) {
            this.appointments.details(appointment, () => this.reload());
        } else {
            this.router.navigate(pageOf(notice));
        }
    }

    markAll(): void {
        this.run(this.service.markAllRead(), () => this.notices.refresh());
    }

    protected fetch(max: number, skip: number): Observable<NoticeDtoPagedResultDto> {
        return this.service.getAll(max, skip);
    }
}
