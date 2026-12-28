import {
    ChangeDetectionStrategy,
    Component,
    EventEmitter,
    inject,
    Injector,
    OnInit,
    signal,
    viewChild,
} from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { isAnswerLost, RequestKey } from '@shared/helpers/request-key';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentDto,
    AppointmentServiceProxy,
    BranchDto,
    BranchServiceProxy,
    RescheduleAppointmentDto,
    SlotDto,
} from '@shared/service-proxies/service-proxies';
import { SlotPickerComponent } from './slot-picker.component';

@Component({
    templateUrl: './reschedule-appointment-dialog.component.html',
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
export class RescheduleAppointmentDialogComponent extends AppComponentBase implements OnInit {
    appointment: AppointmentDto;
    onSave = new EventEmitter<void>();

    readonly bsModalRef = inject(BsModalRef);
    readonly loading = signal(true);
    readonly saving = signal(false);
    readonly branches = signal<BranchDto[]>([]);
    readonly branchId = signal<number>(undefined);
    readonly slot = signal<SlotDto | null>(null);
    readonly slotMissing = signal(false);

    private readonly key = new RequestKey();
    private readonly load = injectDialogLoad();
    private readonly picker = viewChild(SlotPickerComponent);
    private readonly appointments = inject(AppointmentServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.branchService.getAll(100, 0), (result) => {
            this.branches.set(result.items.filter((branch) => branch.isActive));
            const current = this.branches().find((branch) => branch.id === this.appointment.branchId);
            this.branchId.set(current?.id);
            this.loading.set(false);
        });
    }

    save(): void {
        const slot = this.slot();
        this.slotMissing.set(!slot);
        if (!slot) {
            return;
        }

        const content = {
            id: this.appointment.id,
            branchId: this.branchId(),
            scheduleSessionId: slot.scheduleSessionId,
            sessionDate: slot.sessionDate,
            startUtc: slot.startUtc,
        };

        this.saving.set(true);
        this.appointments
            .reschedule(new RescheduleAppointmentDto({ ...content, key: this.key.for(content) }))
            .subscribe({
                next: () => {
                    this.notify.success(this.l('AppointmentMoved'));
                    this.bsModalRef.hide();
                    this.onSave.emit();
                },
                error: (error) => {
                    this.saving.set(false);
                    if (!isAnswerLost(error)) {
                        this.picker()?.reload();
                    }
                },
            });
    }
}
