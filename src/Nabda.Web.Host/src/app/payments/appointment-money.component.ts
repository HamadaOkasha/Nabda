import { ChangeDetectionStrategy, Component, inject, input, OnInit, output, signal } from '@angular/core';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentMoneyDto,
    AppointmentPaymentReview,
    AppointmentPaymentServiceProxy,
    ClinicPaymentMethod,
    RefundDto,
} from '@shared/service-proxies/service-proxies';
import { REVIEW_BADGES } from './payment-status';

/** What was paid for one appointment, and what was given back. */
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

    readonly money = signal<AppointmentMoneyDto | null>(null);
    readonly failed = signal(false);
    readonly badges = REVIEW_BADGES;
    readonly AppointmentPaymentReview = AppointmentPaymentReview;
    readonly ClinicPaymentMethod = ClinicPaymentMethod;

    private readonly service = inject(AppointmentPaymentServiceProxy);

    ngOnInit(): void {
        this.service.getOfAppointment(this.appointmentId()).subscribe({
            next: (money) => {
                this.money.set(money);
                this.loaded.emit(money);
            },
            error: () => this.failed.set(true),
        });
    }

    refundsOf(paymentId: number): RefundDto[] {
        return this.money().refunds.filter((refund) => refund.paymentId === paymentId);
    }
}
