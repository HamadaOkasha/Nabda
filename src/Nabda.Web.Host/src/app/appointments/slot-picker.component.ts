import { ChangeDetectionStrategy, Component, computed, inject, input, model, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, of } from 'rxjs';
import { catchError, switchMap } from 'rxjs/operators';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { addDays, today } from '@shared/helpers/dates';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AvailabilityDto,
    AvailabilityServiceProxy,
    SlotChannel,
    SlotDto,
} from '@shared/service-proxies/service-proxies';

const DAYS = 14;

/** Free times of a service in a branch, two weeks at a time: first the day, then the time. */
@Component({
    selector: 'app-slot-picker',
    templateUrl: './slot-picker.component.html',
    host: { class: 'slot-picker' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [ClockPipe, DayPipe, LocalizePipe, PulseLoaderComponent],
})
export class SlotPickerComponent {
    readonly branchId = input<number>();
    readonly serviceId = input<number>();
    /** For a follow-up: the visit it belongs to. */
    readonly originalAppointmentId = input<number>();
    /** The appointment that moves, whose own time is free for it. */
    readonly movedAppointmentId = input<number>();
    /** Without internet: the times that can be given away, instead of asking the server. */
    readonly offered = input<SlotDto[] | null>(null);
    readonly slot = model<SlotDto | null>(null);

    readonly from = signal(today());
    readonly chosenDay = signal<string | null>(null);
    readonly loading = signal(false);
    readonly failed = signal(false);
    readonly reason = signal<number | null>(null);
    readonly slots = signal<SlotDto[]>([]);
    readonly days = computed(() => [...new Set(this.slots().map((slot) => slot.date))]);
    readonly times = computed(() => this.slots().filter((slot) => slot.date === this.chosenDay()));
    readonly canGoBack = computed(() => this.from() > today());

    private readonly attempt = signal(0);
    private readonly request = computed(() => ({
        branchId: this.branchId(),
        serviceId: this.serviceId(),
        from: this.from(),
        attempt: this.attempt(),
        offered: this.offered(),
    }));
    private readonly availability = inject(AvailabilityServiceProxy);

    constructor() {
        toObservable(this.request)
            .pipe(
                switchMap(({ branchId, serviceId, from, offered }): Observable<Partial<AvailabilityDto> | null> => {
                    this.slot.set(null);
                    this.slots.set([]);
                    this.failed.set(false);
                    if (!branchId || !serviceId) {
                        this.loading.set(false);
                        return of(null);
                    }
                    if (offered) {
                        return of({ slots: offered });
                    }

                    this.loading.set(true);
                    return this.availability
                        .get(
                            branchId,
                            serviceId,
                            from,
                            addDays(from, DAYS - 1),
                            SlotChannel.Clinic,
                            this.originalAppointmentId(),
                            this.movedAppointmentId()
                        )
                        .pipe(
                            catchError(() => {
                                this.loading.set(false);
                                this.failed.set(true);
                                return EMPTY;
                            })
                        );
                }),
                takeUntilDestroyed()
            )
            .subscribe((result) => {
                this.loading.set(false);
                this.reason.set(result?.notBookableReason ?? null);
                this.slots.set((result?.slots ?? []).filter((slot) => slot.reason == null));
                this.chosenDay.set(this.days()[0] ?? null);
            });
    }

    /** Also when someone else has just taken the chosen time. */
    reload(): void {
        this.attempt.update((count) => count + 1);
    }

    showDays(step: 1 | -1): void {
        const from = addDays(this.from(), step * DAYS);
        this.from.set(from < today() ? today() : from);
    }

    chooseDay(day: string): void {
        this.chosenDay.set(day);
        this.slot.set(null);
    }
}
