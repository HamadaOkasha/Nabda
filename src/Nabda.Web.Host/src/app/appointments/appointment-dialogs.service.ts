import { inject, Injectable, Type } from '@angular/core';
import { BsModalRef, BsModalService } from 'ngx-bootstrap/modal';
import { AppointmentDto } from '@shared/service-proxies/service-proxies';
import { VisitDialogComponent } from '../medical/visit-dialog.component';
import { ChargeDialogComponent } from '../payments/charge-dialog.component';
import { MoneyDialogComponent } from '../payments/money-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { AppointmentDetailsDialogComponent } from './appointment-details-dialog.component';
import { BookFollowUpDialogComponent } from './book-follow-up-dialog.component';
import { CancelAppointmentDialogComponent } from './cancel-appointment-dialog.component';
import { CreateAppointmentDialogComponent, WalkInSession } from './create-appointment-dialog.component';
import { RescheduleAppointmentDialogComponent } from './reschedule-appointment-dialog.component';

/** Opens the dialogs of appointments. Each calls back after something was changed. */
@Injectable({ providedIn: 'root' })
export class AppointmentDialogs {
    private readonly modals = inject(BsModalService);
    private readonly dialogs = inject(SetupDialogs);

    create(walkIn: WalkInSession | null, changed: () => void): void {
        this.show(CreateAppointmentDialogComponent, { walkIn }).content.onSave.subscribe(changed);
    }

    details(id: number, changed: () => void): void {
        const dialog = this.show(AppointmentDetailsDialogComponent, { id }).content;
        dialog.onSave.subscribe(changed);
        dialog.onNext.subscribe(({ step, appointment, leftToPay, followUps }) => {
            switch (step) {
                case 'move':
                    return this.move(appointment, changed);
                case 'cancel':
                    return this.cancel(appointment, changed);
                case 'visit':
                    this.dialogs.open(VisitDialogComponent, { appointmentId: appointment.id }, changed);
                    return;
                case 'followUp':
                    this.dialogs.open(BookFollowUpDialogComponent, { original: appointment, followUps }, changed);
                    return;
                case 'pay':
                    return this.pay(appointment, leftToPay, changed);
                case 'charge':
                    return this.addCharge(appointment, changed);
            }
        });
    }

    private pay({ id, patientName }: AppointmentDto, max: number, changed: () => void): void {
        this.dialogs.open(MoneyDialogComponent, { kind: 'record', appointmentId: id, patientName, max }, () => {
            changed();
            this.details(id, changed);
        });
    }

    private addCharge({ id }: AppointmentDto, changed: () => void): void {
        this.dialogs.open(ChargeDialogComponent, { appointmentId: id }, () => {
            changed();
            this.details(id, changed);
        });
    }

    private move(appointment: AppointmentDto, changed: () => void): void {
        this.show(RescheduleAppointmentDialogComponent, { appointment }).content.onSave.subscribe(changed);
    }

    private cancel(appointment: AppointmentDto, changed: () => void): void {
        this.show(CancelAppointmentDialogComponent, { appointment }).content.onSave.subscribe(changed);
    }

    private show<T extends object>(component: Type<T>, initialState: Partial<T>): BsModalRef<T> {
        // A click beside the dialog must not lose what was typed
        return this.modals.show(component, { class: 'modal-lg', ignoreBackdropClick: true, initialState });
    }
}
