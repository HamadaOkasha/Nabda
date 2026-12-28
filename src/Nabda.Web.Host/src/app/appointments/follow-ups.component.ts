import { ChangeDetectionStrategy, Component, inject, input, OnInit, output, signal } from '@angular/core';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppointmentStatus, FollowUpsDto, FollowUpServiceProxy } from '@shared/service-proxies/service-proxies';
import { STATUS_BADGES } from './appointment-status';

/** What a completed visit gives its patient, and the follow-ups that were booked. Nothing if it gives none. */
@Component({
    selector: 'app-follow-ups',
    templateUrl: './follow-ups.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [ClockPipe, DayPipe, LocalizePipe],
})
export class FollowUpsComponent implements OnInit {
    readonly appointmentId = input.required<number>();
    readonly loaded = output<FollowUpsDto>();

    readonly followUps = signal<FollowUpsDto | null>(null);
    readonly failed = signal(false);
    readonly badges = STATUS_BADGES;
    readonly AppointmentStatus = AppointmentStatus;

    private readonly service = inject(FollowUpServiceProxy);

    ngOnInit(): void {
        this.service.getForAppointment(this.appointmentId()).subscribe({
            next: (followUps) => {
                this.followUps.set(followUps);
                this.loaded.emit(followUps);
            },
            error: () => this.failed.set(true),
        });
    }
}
