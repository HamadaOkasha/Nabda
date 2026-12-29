import { ChangeDetectionStrategy, Component, inject, input, OnInit, output, signal } from '@angular/core';
import { PermissionCheckerService } from 'abp-ng2-module';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentMoneyDto,
    AppointmentPaymentReview,
    AppointmentPaymentServiceProxy,
    ChargeDto,
    ClinicPaymentMethod,
    RefundDto,
    VoidChargeDto,
} from '@shared/service-proxies/service-proxies';
import { ReasonDialogComponent } from '../platform/reason-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { REVIEW_BADGES } from './payment-status';

/** What one appointment costs, what was paid for it, and what was given back. */
@Component({
    selector: 'app-appointment-money',
    templateUrl: './appointment-money.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe],
})
export class AppointmentMoneyComponent implements OnInit {
    readonly appointmentId = input.required<number>();
    readonly loaded = output<AppointmentMoneyDto>();
    /** A charge was taken back. */
    readonly changed = output<void>();
    readonly addCharge = output<void>();

    readonly money = signal<AppointmentMoneyDto | null>(null);
    readonly failed = signal(false);
    readonly badges = REVIEW_BADGES;
    readonly AppointmentPaymentReview = AppointmentPaymentReview;
    readonly ClinicPaymentMethod = ClinicPaymentMethod;

    readonly canChange = inject(PermissionCheckerService).isGranted('Clinic.Payments.Verify');

    private readonly service = inject(AppointmentPaymentServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    ngOnInit(): void {
        this.load();
    }

    refundsOf(paymentId: number): RefundDto[] {
        return this.money().refunds.filter((refund) => refund.paymentId === paymentId);
    }

    voidCharge({ id, description }: ChargeDto): void {
        const act = (reason: string) => this.service.voidCharge(new VoidChargeDto({ id, reason }));
        const heading = `${abp.localization.localize('VoidCharge', 'Nabda')}: ${description}`;
        const initialState = { heading, hint: abp.localization.localize('VoidChargeHint', 'Nabda'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {
            this.load();
            this.changed.emit();
        });
    }

    private load(): void {
        this.service.getOfAppointment(this.appointmentId()).subscribe({
            next: (money) => {
                this.money.set(money);
                this.loaded.emit(money);
            },
            error: () => this.failed.set(true),
        });
    }
}
