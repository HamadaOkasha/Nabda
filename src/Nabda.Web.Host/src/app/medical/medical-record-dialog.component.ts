import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    MedicalRecordDto,
    MedicalRecordServiceProxy,
    SaveMedicalRecordInput,
} from '@shared/service-proxies/service-proxies';
import { TypedDialog } from './typed-dialog';

@Component({
    templateUrl: './medical-record-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class MedicalRecordDialogComponent extends TypedDialog implements OnInit {
    patientId: number;
    record: MedicalRecordDto;

    /** With one field for each, in the order in which they matter. */
    readonly fields = [
        { key: 'allergies', label: 'Allergies' },
        { key: 'chronicDiseases', label: 'ChronicDiseases' },
        { key: 'currentMedications', label: 'CurrentMedications' },
        { key: 'history', label: 'MedicalHistory' },
        { key: 'notes', label: 'MedicalNotes' },
    ] as const;
    texts = { allergies: '', chronicDiseases: '', currentMedications: '', history: '', notes: '' };
    private readonly service = inject(MedicalRecordServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        for (const { key } of this.fields) {
            this.texts[key] = this.record[key] ?? '';
        }
        this.remember();
    }

    save(): void {
        this.submit(
            this.service.save(
                new SaveMedicalRecordInput({
                    ...this.texts,
                    patientId: this.patientId,
                    versionNumber: this.record.versionNumber,
                })
            )
        );
    }

    protected typed(): string {
        return JSON.stringify(this.texts);
    }
}
