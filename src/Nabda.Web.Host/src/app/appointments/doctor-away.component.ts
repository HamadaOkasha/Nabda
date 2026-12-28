import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { ClockPipe, DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppointmentDto, AppointmentServiceProxy, SetContactedDto } from '@shared/service-proxies/service-proxies';
import { AppointmentDialogs } from './appointment-dialogs.service';

/** What was booked for a time that a leave or closure has taken since: who still has to be told, and moved. */
@Component({
    templateUrl: './doctor-away.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [ClockPipe, DayPipe, InstantPipe, LocalizePipe, PageStateComponent, RouterLink],
})
export class DoctorAwayComponent extends LoadedPage<AppointmentDto[]> {
    readonly canContact = this.isGranted('Clinic.Appointments.Edit');

    private readonly service = inject(AppointmentServiceProxy);
    private readonly dialogs = inject(AppointmentDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    setContacted({ id }: AppointmentDto, isContacted: boolean): void {
        this.run(this.service.setContacted(new SetContactedDto({ id, isContacted })));
    }

    /** Moves or cancels it there. */
    show({ id }: AppointmentDto): void {
        this.dialogs.details(id, () => this.reload());
    }

    protected load(): Observable<AppointmentDto[]> {
        return this.service.getWithoutDoctor().pipe(map(({ items }) => items));
    }
}
