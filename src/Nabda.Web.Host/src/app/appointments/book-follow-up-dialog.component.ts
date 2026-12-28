import {
    ChangeDetectionStrategy,
    Component,
    computed,
    inject,
    Injector,
    OnInit,
    signal,
    viewChild,
} from '@angular/core';
import { forkJoin, of } from 'rxjs';
import { catchError, switchMap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { isAnswerLost, RequestKey } from '@shared/helpers/request-key';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentDto,
    BookFollowUpDto,
    BranchDto,
    BranchServiceProxy,
    FollowUpsDto,
    FollowUpServiceProxy,
    Int64EntityDto,
    QueueServiceProxy,
    QueueSessionDto,
    SlotDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';
import { SlotPickerComponent } from './slot-picker.component';

/** Books a follow-up of a visit: at a free time, or for a patient who is already here. */
@Component({
    templateUrl: './book-follow-up-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalHeaderComponent,
        AbpModalFooterComponent,
        ClockPipe,
        DayPipe,
        LocalizePipe,
        SlotPickerComponent,
    ],
})
export class BookFollowUpDialogComponent extends SetupDialog implements OnInit {
    /** The first visit. */
    original: AppointmentDto;
    followUps: FollowUpsDto;

    readonly loading = signal(true);
    readonly branches = signal<BranchDto[]>([]);
    readonly branchId = signal<number>(undefined);
    readonly slot = signal<SlotDto | null>(null);
    readonly slotMissing = signal(false);
    readonly isHere = signal(false);
    readonly session = signal<QueueSessionDto>(undefined);
    /** Of today, for someone who is here. */
    readonly sessions = computed(() => this.allSessions().filter((session) => session.branchId === this.branchId()));

    private readonly allSessions = signal<QueueSessionDto[]>([]);
    private readonly key = new RequestKey();
    private readonly load = injectDialogLoad();
    private readonly picker = viewChild(SlotPickerComponent);
    private readonly service = inject(FollowUpServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);
    private readonly queue = inject(QueueServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        const sessions = this.isGranted('Clinic.Queue')
            ? this.queue.get(undefined, undefined).pipe(catchError(() => of(null)))
            : of(null);
        this.load(forkJoin([this.branchService.getAll(100, 0), sessions]), ([branches, today]) => {
            this.branches.set(
                branches.items.filter((branch) => branch.isActive && this.followUps.branchIds.includes(branch.id))
            );
            this.allSessions.set(today?.sessions ?? []);
            const same = this.branches().find((branch) => branch.id === this.original.branchId);
            this.setBranch((same ?? this.branches()[0])?.id);
            this.loading.set(false);
        });
    }

    setBranch(id: number): void {
        this.branchId.set(id);
        this.session.set(this.sessions().length === 1 ? this.sessions()[0] : undefined);
        this.isHere.update((isHere) => isHere && this.sessions().length > 0);
    }

    save(): void {
        const isWalkIn = this.isHere();
        const slot = isWalkIn ? null : this.slot();
        this.slotMissing.set(!isWalkIn && !slot);
        if (this.slotMissing()) {
            return;
        }

        const content = {
            originalAppointmentId: this.original.id,
            branchId: this.branchId(),
            scheduleSessionId: slot?.scheduleSessionId ?? this.session().scheduleSessionId,
            sessionDate: slot?.sessionDate ?? this.session().date,
            startUtc: slot?.startUtc,
            isWalkIn,
        };

        this.submit(
            this.service.book(new BookFollowUpDto({ ...content, key: this.key.for(content) })).pipe(
                // It is booked: if joining the queue fails, the reception does it there
                switchMap(({ id }) =>
                    isWalkIn
                        ? this.queue.checkIn(new Int64EntityDto({ id })).pipe(catchError(() => of(null)))
                        : of(null)
                ),
                catchError((error) => {
                    // After a lost answer the choice stays, so that trying again cannot book twice
                    if (!isAnswerLost(error)) {
                        this.picker()?.reload();
                    }
                    throw error;
                })
            ),
            'AppointmentBooked'
        );
    }
}
