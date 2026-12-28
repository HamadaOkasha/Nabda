import { ChangeDetectionStrategy, Component, EventEmitter, inject, Injector, signal } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppointmentDto, AppointmentServiceProxy, CancelAppointmentDto } from '@shared/service-proxies/service-proxies';

@Component({
    templateUrl: './cancel-appointment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, ClockPipe, DayPipe, LocalizePipe],
})
export class CancelAppointmentDialogComponent extends AppComponentBase {
    appointment: AppointmentDto;
    onSave = new EventEmitter<void>();

    readonly bsModalRef = inject(BsModalRef);
    readonly saving = signal(false);
    isForPatient: boolean;
    reason = '';

    private readonly appointments = inject(AppointmentServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.saving.set(true);
        this.appointments
            .cancel(
                new CancelAppointmentDto({
                    id: this.appointment.id,
                    isForPatient: this.isForPatient,
                    reason: this.reason,
                })
            )
            .subscribe({
                next: () => {
                    this.notify.success(this.l('AppointmentCancelled'));
                    this.bsModalRef.hide();
                    this.onSave.emit();
                },
                error: () => this.saving.set(false),
            });
    }
}
