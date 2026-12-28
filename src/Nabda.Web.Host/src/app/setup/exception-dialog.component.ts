import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { Router } from '@angular/router';
import { ConfirmedChange } from '@shared/confirmed-change';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    CreateScheduleExceptionDto,
    ScheduleExceptionServiceProxy,
    ScheduleExceptionType,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';
import { toApiTime } from './week';

/** Days, or some hours of them, without appointments. */
@Component({
    templateUrl: './exception-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ExceptionDialogComponent extends SetupDialog {
    branches: BranchDto[] = [];

    readonly types = [ScheduleExceptionType.Leave, ScheduleExceptionType.Closure];
    readonly ScheduleExceptionType = ScheduleExceptionType;
    readonly today = today();

    type = ScheduleExceptionType.Leave;
    branchId?: number;
    fromDate = this.today;
    toDate = this.today;
    isWholeDay = true;
    startTime = '';
    endTime = '';
    reason = '';

    /** How many appointments the user agreed to. */
    private affected = 0;

    private readonly router = inject(Router);
    private readonly service = inject(ScheduleExceptionServiceProxy);
    private readonly confirmed = inject(ConfirmedChange);

    constructor(injector: Injector) {
        super(injector);
        // Someone has to tell those patients
        this.onSave.subscribe(() => {
            if (this.affected && this.isGranted('Clinic.Appointments.View')) {
                this.router.navigate(['/app/appointments/doctor-away']);
            }
        });
    }

    setFrom(day: string): void {
        this.fromDate = day;
        if (this.toDate < day) {
            this.toDate = day;
        }
    }

    save(): void {
        this.submit(
            this.confirmed.save((confirmedAppointmentCount) => {
                this.affected = confirmedAppointmentCount;
                return this.service.create(
                    new CreateScheduleExceptionDto({
                        type: this.type,
                        branchId: this.branchId,
                        scheduleSessionId: undefined,
                        fromDate: this.fromDate,
                        toDate: this.toDate,
                        startTime: this.isWholeDay ? undefined : toApiTime(this.startTime),
                        endTime: this.isWholeDay ? undefined : toApiTime(this.endTime),
                        reason: this.reason || undefined,
                        confirmedAppointmentCount,
                    })
                );
            })
        );
    }
}
