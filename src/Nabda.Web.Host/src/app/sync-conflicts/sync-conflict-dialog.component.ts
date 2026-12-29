import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { finalize } from 'rxjs/operators';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { ClockPipe, DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ApplyPlaceDto,
    ApplySyncConflictDto,
    AppointmentStatus,
    ConflictsAppliedDto,
    DismissSyncConflictDto,
    Int64EntityDto,
    OfflineOperationType,
    OfflineVisitDto,
    SlotDto,
    SyncConflictDetailsDto,
    SyncConflictServiceProxy,
    SyncConflictStatus,
    SyncReason,
    VisitChoice,
} from '@shared/service-proxies/service-proxies';
import { SlotPickerComponent } from '../appointments/slot-picker.component';
import { MedicalTextsComponent } from '../medical/medical-texts.component';
import { SetupDialog } from '../setup/setup-dialog';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { MergeVisitDialogComponent } from './merge-visit-dialog.component';

/** One thing that was done offline: do it after all, in another way, or say why not. */
@Component({
    templateUrl: './sync-conflict-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalHeaderComponent,
        ClockPipe,
        DayPipe,
        InstantPipe,
        LocalizePipe,
        MedicalTextsComponent,
        PulseLoaderComponent,
        SlotPickerComponent,
    ],
})
export class SyncConflictDialogComponent extends SetupDialog implements OnInit {
    id: number;

    readonly conflict = signal<SyncConflictDetailsDto | null>(null);
    readonly slot = signal<SlotDto | null>(null);
    readonly isDismissing = signal(false);
    readonly isMedical = computed(() => this.conflict()?.type === OfflineOperationType.SaveVisit);
    /** Another place helps only a booking that has one. */
    readonly canMove = computed(() => !!this.conflict()?.booking && !this.conflict().booking.isWalkIn);
    readonly Type = OfflineOperationType;
    readonly Reason = SyncReason;
    readonly Status = SyncConflictStatus;
    readonly AppointmentStatus = AppointmentStatus;
    readonly VisitChoice = VisitChoice;
    note = '';
    /** Empty keeps the number that was typed offline. */
    phoneNumber = '';

    private readonly load = injectDialogLoad();
    private readonly service = inject(SyncConflictServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.service.get(this.id), (conflict) => this.conflict.set(conflict));
    }

    /** At the time that was chosen here, or else as it was asked for. */
    book(): void {
        if (this.canMove() && this.slot()) {
            this.bookAt();
        } else {
            this.apply();
        }
    }

    apply(): void {
        const input = { id: this.id, phoneNumber: this.phoneNumber || undefined } as ApplySyncConflictDto;
        this.do(this.service.apply(new ApplySyncConflictDto(input)));
    }

    bookAt(): void {
        const { scheduleSessionId, sessionDate, startUtc } = this.slot();
        const place = new ApplyPlaceDto({ scheduleSessionId, sessionDate, startUtc });
        const input = { id: this.id, place, phoneNumber: this.phoneNumber || undefined } as ApplySyncConflictDto;
        this.do(this.service.apply(new ApplySyncConflictDto(input)));
    }

    admit(): void {
        this.do(this.service.admit(new Int64EntityDto({ id: this.id })));
    }

    choose(visitChoice: VisitChoice): void {
        const versionNumber = this.conflict().serverVisit?.versionNumber ?? 0;
        const visit = new OfflineVisitDto({ versionNumber } as OfflineVisitDto);
        this.do(
            this.service.apply(new ApplySyncConflictDto({ id: this.id, visitChoice, visit } as ApplySyncConflictDto))
        );
    }

    merge(): void {
        this.dialogs.open(MergeVisitDialogComponent, { conflict: this.conflict() }, () => this.finish());
    }

    dismiss(): void {
        this.submit(
            this.service.dismiss(new DismissSyncConflictDto({ id: this.id, note: this.note })),
            'SyncDismissed'
        );
    }

    /** What waited for it was done too, unless something else is in the way. */
    private do(action: Observable<ConflictsAppliedDto>): void {
        this.saving.set(true);
        action.pipe(finalize(() => this.saving.set(false))).subscribe({
            next: (result) => {
                this.notify.success(this.l('SyncApplied', result.applied));
                if (result.message) {
                    this.message.info(result.message, this.l('SyncRestWaits'));
                }
                this.finish();
            },
            error: () => {},
        });
    }

    private finish(): void {
        this.bsModalRef.hide();
        this.onSave.emit();
    }
}
