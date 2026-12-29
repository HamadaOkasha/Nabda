import { ChangeDetectionStrategy, Component, EventEmitter, inject, Injector, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { ClockPipe, DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentAction,
    AppointmentActor,
    AppointmentDetailsDto,
    AppointmentServiceProxy,
    AppointmentSource,
    AppointmentStatus,
    AppointmentType,
    FollowUpsDto,
    Int64EntityDto,
} from '@shared/service-proxies/service-proxies';
import { AppointmentMoneyComponent } from '../payments/appointment-money.component';
import { STATUS_BADGES } from './appointment-status';
import { FollowUpsComponent } from './follow-ups.component';
import { ProcedureRequirementsComponent } from './procedure-requirements.component';

export type NextStep = 'move' | 'cancel' | 'pay' | 'visit' | 'followUp' | 'charge';

/** Everything about one appointment, and what can still be done with it. */
@Component({
    templateUrl: './appointment-details-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        AbpModalHeaderComponent,
        AppointmentMoneyComponent,
        ClockPipe,
        DayPipe,
        FollowUpsComponent,
        InstantPipe,
        LocalizePipe,
        ProcedureRequirementsComponent,
        PulseLoaderComponent,
        RouterLink,
    ],
})
export class AppointmentDetailsDialogComponent extends AppComponentBase implements OnInit {
    id: number;
    onSave = new EventEmitter<void>();
    /** This dialog closes and another one goes on. */
    onNext = new EventEmitter<{
        step: NextStep;
        appointment: AppointmentDetailsDto;
        leftToPay: number;
        followUps: FollowUpsDto;
    }>();

    readonly bsModalRef = inject(BsModalRef);
    readonly appointment = signal<AppointmentDetailsDto | null>(null);
    readonly saving = signal(false);
    /** Null until it is known. */
    readonly leftToPay = signal<number | null>(null);
    readonly followUps = signal<FollowUpsDto | null>(null);
    readonly seesPayments = this.isGranted('Clinic.Payments.View');
    readonly canOpenPatient = this.isGranted('Clinic.Patients.View');
    readonly badges = STATUS_BADGES;
    readonly AppointmentStatus = AppointmentStatus;
    readonly AppointmentSource = AppointmentSource;
    readonly AppointmentType = AppointmentType;
    readonly AppointmentAction = AppointmentAction;
    readonly AppointmentActor = AppointmentActor;

    private readonly load = injectDialogLoad();
    private readonly appointments = inject(AppointmentServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.appointments.get(this.id), (result) => this.appointment.set(result));
    }

    isOpen(): boolean {
        return [AppointmentStatus.Pending, AppointmentStatus.Confirmed, AppointmentStatus.ReschedulingPending].includes(
            this.appointment().status
        );
    }

    canPay(): boolean {
        return this.leftToPay() > 0 && this.isGranted('Clinic.Payments.Verify');
    }

    canBookFollowUp(): boolean {
        return !!this.followUps()?.canBook && this.isGranted('Clinic.Appointments.Create');
    }

    /** The dialog itself tells whether writing is still possible. */
    canOpenVisit(): boolean {
        return this.appointment().status === AppointmentStatus.Completed && this.isGranted('Clinic.Medical.View');
    }

    confirm(): void {
        this.saving.set(true);
        this.appointments.confirm(new Int64EntityDto({ id: this.id })).subscribe({
            next: () => {
                this.notify.success(this.l('AppointmentConfirmed'));
                this.bsModalRef.hide();
                this.onSave.emit();
            },
            error: () => this.saving.set(false),
        });
    }

    /** The price has changed, here and in the list. */
    chargeRemoved(): void {
        this.onSave.emit();
        this.appointments.get(this.id).subscribe((result) => this.appointment.set(result));
    }

    goTo(step: NextStep): void {
        this.bsModalRef.hide();
        this.onNext.emit({
            step,
            appointment: this.appointment(),
            leftToPay: this.leftToPay(),
            followUps: this.followUps(),
        });
    }
}
