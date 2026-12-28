import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ApplySyncConflictDto,
    AppointmentVisitDto,
    MedicalVisitDto,
    MedicalVisitServiceProxy,
    MedicineDto,
    OfflineVisitDto,
    SyncConflictDetailsDto,
    SyncConflictServiceProxy,
    VisitChoice,
} from '@shared/service-proxies/service-proxies';
import { MedicalTextsComponent } from '../medical/medical-texts.component';
import { VisitDialogComponent } from '../medical/visit-dialog.component';

const TEXTS = ['complaint', 'diagnosis', 'treatment', 'notes', 'recommendations'] as const;

/** One text from two: starts with both, for the doctor to put in order. */
@Component({
    templateUrl: '../medical/visit-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalFooterComponent,
        AbpModalHeaderComponent,
        DayPipe,
        LocalizePipe,
        MedicalTextsComponent,
        PulseLoaderComponent,
    ],
})
export class MergeVisitDialogComponent extends VisitDialogComponent implements OnInit {
    conflict: SyncConflictDetailsDto;

    private readonly conflicts = inject(SyncConflictServiceProxy);
    private readonly visits = inject(MedicalVisitServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    override ngOnInit(): void {
        this.load(this.visits.getForAppointment(this.conflict.appointmentId), (context) => {
            const { visit: offline, serverVisit: server } = this.conflict;
            const visit = new MedicalVisitDto({
                ...context.visit,
                isVoided: false,
                versionNumber: server?.versionNumber ?? 0,
                medicines: joinMedicines(server?.medicines, offline.medicines),
                recommendedFollowUpDate: offline.recommendedFollowUpDate ?? server?.recommendedFollowUpDate,
            });
            for (const key of TEXTS) {
                visit[key] = joinTexts(server?.[key], offline[key]);
            }
            this.show(new AppointmentVisitDto({ ...context, canWrite: true, visit }));
        });
    }

    override save(): void {
        const visit = new OfflineVisitDto(this.written());
        const input = { id: this.conflict.id, visitChoice: VisitChoice.Merged, visit } as ApplySyncConflictDto;
        this.submit(this.conflicts.apply(new ApplySyncConflictDto(input)));
    }
}

function joinTexts(first?: string, second?: string): string {
    return [...new Set([first, second].filter((text) => !!text))].join('\n\n');
}

function joinMedicines(first: MedicineDto[] = [], second: MedicineDto[] = []): MedicineDto[] {
    const isKnown = (medicine: MedicineDto) =>
        first.some((m) => m.name === medicine.name && m.instructions === medicine.instructions);
    return [...first, ...second.filter((medicine) => !isKnown(medicine))];
}
