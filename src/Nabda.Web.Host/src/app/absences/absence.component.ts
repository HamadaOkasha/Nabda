import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { formatDay, formatTime, formatWeekday } from '@shared/helpers/dates';
import { LoadedPage } from '@shared/loaded-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AbsenceOutcome,
    AbsencePlaceDto,
    AbsenceSessionDto,
    AppointmentActor,
    AppointmentPaymentStatus,
    EmergencyAbsenceDetailsDto,
    EmergencyAbsenceServiceProxy,
    EndEmergencyAbsenceDto,
} from '@shared/service-proxies/service-proxies';
import { AppointmentDialogs } from '../appointments/appointment-dialogs.service';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { ABSENCE_BADGES, absenceState } from './absence-state';
import { ShortenAbsenceDialogComponent } from './shorten-absence-dialog.component';

const OUTCOME_BADGES: Record<AbsenceOutcome, string> = {
    [AbsenceOutcome.Moved]: 'badge-success',
    [AbsenceOutcome.RefundAsked]: 'badge-secondary',
    [AbsenceOutcome.CancelledByClinic]: 'badge-secondary',
    [AbsenceOutcome.Restored]: 'badge-success',
};

/** One absence, and what became of every appointment it took the time of. */
@Component({
    templateUrl: './absence.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, RouterLink],
})
export class AbsenceComponent extends LoadedPage<EmergencyAbsenceDetailsDto> {
    readonly AbsenceOutcome = AbsenceOutcome;
    readonly AppointmentActor = AppointmentActor;
    readonly AppointmentPaymentStatus = AppointmentPaymentStatus;
    readonly stateOf = absenceState;
    readonly badges = ABSENCE_BADGES;
    readonly outcomeBadges = OUTCOME_BADGES;
    readonly canViewAppointments = this.isGranted('Clinic.Appointments.View');

    private readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));
    private readonly service = inject(EmergencyAbsenceServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly appointments = inject(AppointmentDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    place({ branchName, date, startTime }: AbsencePlaceDto): string {
        return `${formatDay(date)}${startTime ? ` ${formatTime(startTime)}` : ''} - ${branchName}`;
    }

    sessionName({ branchName, dayOfWeek, validFrom, startTime, endTime }: AbsenceSessionDto): string {
        const day = dayOfWeek === undefined || dayOfWeek === null ? formatDay(validFrom) : formatWeekday(dayOfWeek);
        return `${day}, ${this.l('TimeRange', formatTime(startTime), formatTime(endTime))} - ${branchName}`;
    }

    shorten(): void {
        this.dialogs.open(ShortenAbsenceDialogComponent, { id: this.id }, () => this.reload());
    }

    end(): void {
        const question = absenceState(this.data()) === 'Coming' ? 'CancelAbsenceQuestion' : 'EndAbsenceQuestion';
        this.ask(question, '', () =>
            this.run(
                this.service.end(new EndEmergencyAbsenceDto({ id: this.id, toDate: undefined, toTime: undefined })),
                ({ restoredCount }) => this.notify.success(this.l('AbsenceRestoredCount', restoredCount))
            )
        );
    }

    show(appointmentId: number): void {
        this.appointments.details(appointmentId, () => this.reload());
    }

    protected load(): Observable<EmergencyAbsenceDetailsDto> {
        return this.service.get(this.id);
    }
}
