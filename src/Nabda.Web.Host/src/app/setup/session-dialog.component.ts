import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { concat, defer, Observable } from 'rxjs';
import { last, tap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { ConfirmedChange } from '@shared/confirmed-change';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { formatWeekday, today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BreakDto,
    CreateSessionDto,
    DayOfWeek,
    ScheduleMode,
    ScheduleSessionServiceProxy,
    ServiceDto,
    SessionDto,
    UpdateSessionDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from './setup-dialog';
import { toApiTime, WEEK } from './week';

const MAX_BREAKS = 10;

/** The hours of one day of the week. New ones can be given to several days at once. */
@Component({
    templateUrl: './session-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class SessionDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    session?: SessionDto;
    branches: BranchDto[] = [];
    services: ServiceDto[] = [];
    branchId?: number;

    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly maxBreaks = MAX_BREAKS;
    readonly week = WEEK.map((id) => ({ id, name: formatWeekday(id) }));
    readonly modes = [ScheduleMode.Duration, ScheduleMode.DailyCapacity, ScheduleMode.Hybrid];
    readonly ScheduleMode = ScheduleMode;
    readonly days = signal<ReadonlySet<DayOfWeek>>(new Set());
    readonly dayMissing = signal(false);
    readonly branch = signal<number | undefined>(undefined);
    readonly mode = signal(ScheduleMode.Duration);
    readonly serviceIds = signal<ReadonlySet<number>>(new Set());
    readonly breaks = signal<{ from: string; to: string }[]>([]);
    /** Filled on ngOnInit, before the first use. */
    readonly branchServices = computed(() =>
        this.services.filter((service) => service.branchIds.includes(this.branch()))
    );

    startTime = '';
    endTime = '';
    slotMinutes: number | null = 15;
    capacity: number | null = null;
    clinicReservedSlots: number | null = 0;
    onlineBookingEnabled = true;
    validFrom = today();
    validTo = '';

    private someSaved = false;
    private readonly api = inject(ScheduleSessionServiceProxy);
    private readonly confirmed = inject(ConfirmedChange);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        const session = this.session;
        this.branch.set(
            session?.branchId ?? this.branchId ?? (this.branches.length === 1 ? this.branches[0].id : undefined)
        );
        if (session) {
            this.days.set(new Set([session.dayOfWeek]));
            this.startTime = session.startTime.slice(0, 5);
            this.endTime = session.endTime.slice(0, 5);
            this.mode.set(session.mode);
            this.slotMinutes = session.slotMinutes || 15;
            this.capacity = session.capacity ?? null;
            this.clinicReservedSlots = session.clinicReservedSlots;
            this.onlineBookingEnabled = session.onlineBookingEnabled;
            this.validFrom = session.validFrom;
            this.validTo = session.validTo ?? '';
            this.serviceIds.set(new Set(session.serviceIds));
            this.breaks.set(session.breaks.map((b) => ({ from: b.startTime.slice(0, 5), to: b.endTime.slice(0, 5) })));
        }
    }

    toggleDay(day: DayOfWeek): void {
        // An existing one stays on one day
        this.days.set(this.session ? new Set([day]) : this.toggled(this.days(), day));
        this.dayMissing.set(false);
    }

    toggleService(id: number): void {
        this.serviceIds.set(this.toggled(this.serviceIds(), id));
    }

    setBranch(id: number): void {
        this.branch.set(id);
        const offered = this.branchServices().map((service) => service.id);
        this.serviceIds.set(new Set([...this.serviceIds()].filter((serviceId) => offered.includes(serviceId))));
    }

    addBreak(): void {
        this.breaks.update((breaks) => [...breaks, { from: '', to: '' }]);
    }

    removeBreak(index: number): void {
        this.breaks.update((breaks) => breaks.filter((_, i) => i !== index));
    }

    override close(): void {
        super.close();
        if (this.someSaved) {
            this.onSave.emit();
        }
    }

    save(): void {
        this.dayMissing.set(!this.days().size);
        if (this.dayMissing()) {
            return;
        }

        this.submit(this.session ? this.update() : this.createAll());
    }

    private update(): Observable<unknown> {
        return this.confirmed.save((confirmedAppointmentCount) =>
            this.api.update(
                new UpdateSessionDto({
                    ...this.contentFor([...this.days()][0]),
                    id: this.session.id,
                    confirmedAppointmentCount,
                })
            )
        );
    }

    /** One after the other. A day that was saved is no longer chosen, so trying again never repeats it. */
    private createAll(): Observable<unknown> {
        const days = WEEK.filter((day) => this.days().has(day));
        return concat(
            ...days.map((day) =>
                defer(() =>
                    this.api.create(new CreateSessionDto({ ...this.contentFor(day), branchId: this.branch() }))
                ).pipe(
                    tap(() => {
                        this.someSaved = true;
                        this.days.set(this.toggled(this.days(), day));
                    })
                )
            )
        ).pipe(last());
    }

    private contentFor(dayOfWeek: DayOfWeek) {
        const mode = this.mode();
        return {
            dayOfWeek,
            startTime: toApiTime(this.startTime),
            endTime: toApiTime(this.endTime),
            mode,
            slotMinutes: mode === ScheduleMode.DailyCapacity ? 0 : this.slotMinutes,
            capacity: mode === ScheduleMode.Duration ? undefined : this.capacity,
            clinicReservedSlots: this.clinicReservedSlots ?? 0,
            onlineBookingEnabled: this.onlineBookingEnabled,
            validFrom: this.validFrom,
            validTo: this.validTo || undefined,
            breaks: this.breaks().map((b) => new BreakDto({ startTime: toApiTime(b.from), endTime: toApiTime(b.to) })),
            serviceIds: [...this.serviceIds()],
        };
    }

    private toggled<T>(set: ReadonlySet<T>, item: T): ReadonlySet<T> {
        const copy = new Set(set);
        if (!copy.delete(item)) {
            copy.add(item);
        }
        return copy;
    }
}
