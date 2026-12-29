import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit } from '@angular/core';
import moment from 'moment';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { OfflineSession } from '@shared/offline/offline-session';
import { OfflineWork } from '@shared/offline/offline-work';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    ICreateAppointmentDto,
    OfflineOperationType,
    PatientConsentDto,
    ServiceDto,
    SlotDto,
} from '@shared/service-proxies/service-proxies';
import { CreateAppointmentDialogComponent } from '../appointments/create-appointment-dialog.component';
import { ProcedureRequirementsComponent } from '../appointments/procedure-requirements.component';
import { SlotPickerComponent } from '../appointments/slot-picker.component';

/** Books without internet, from the places that are kept for the clinic. */
@Component({
    templateUrl: '../appointments/create-appointment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalHeaderComponent,
        AbpModalFooterComponent,
        LocalizePipe,
        ProcedureRequirementsComponent,
        PulseLoaderComponent,
        SlotPickerComponent,
    ],
})
export class OfflineBookDialogComponent extends CreateAppointmentDialogComponent implements OnInit {
    override readonly offered = computed(() =>
        (this.work.view()?.places ?? [])
            .filter((place) => place.serviceId === this.serviceId())
            .map(
                (place) =>
                    ({ ...place, startUtc: place.startUtc ? moment(place.startUtc) : undefined }) as unknown as SlotDto
            )
    );

    private readonly work = inject(OfflineWork);
    private readonly session = inject(OfflineSession);

    constructor(injector: Injector) {
        super(injector);
    }

    override ngOnInit(): void {
        const { sessions, services, consent } = this.session.content();
        const branches = new Map(
            sessions
                .filter((session) => services.some((service) => service.branchIds.includes(session.branchId)))
                .map((session) => [session.branchId, { id: session.branchId, name: session.branchName } as BranchDto])
        );
        const offered = services.filter(
            (service) => !this.walkIn || service.scheduleSessionIds.includes(this.walkIn.scheduleSessionId)
        );
        this.show([...branches.values()], offered as unknown as ServiceDto[], consent as PatientConsentDto);
    }

    protected override book(content: Omit<ICreateAppointmentDto, 'key'>): void {
        void this.store(content);
    }

    private async store(content: Omit<ICreateAppointmentDto, 'key'>): Promise<void> {
        try {
            const id = await this.work.add(null, {
                type: OfflineOperationType.Book,
                booking: { ...content, startUtc: content.startUtc?.toISOString() },
            });
            const item =
                this.walkIn &&
                this.work.can('Clinic.Queue') &&
                this.work.view()?.items.find((i) => i.bookingOperationId === id);
            if (item) {
                await this.work.checkIn(item); // They are here already
            }
            this.notify.success(this.l('SavedOnThisDevice'));
            this.bsModalRef.hide();
            this.onSave.emit();
        } catch (error) {
            console.error(error);
            this.message.error(this.l('OfflineSaveFailed'));
            this.saving.set(false);
        }
    }
}
