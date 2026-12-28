import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { OfflineRecord } from '@shared/offline/offline-types';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MedicalTextsComponent } from '../medical/medical-texts.component';

/** What this browser has of a patient's record: the summary and the last visits. */
@Component({
    template: `
        <abp-modal-header [title]="patientName" (onCloseClick)="bsModalRef.hide()"></abp-modal-header>
        <div class="modal-body">
            <p class="text-muted">{{ 'OfflineRecordHint' | localize }}</p>
            @if (record.allergies) {
                <div class="alert alert-danger">
                    <strong>{{ 'Allergies' | localize }}</strong>
                    <div class="typed-text">{{ record.allergies }}</div>
                </div>
            }
            <app-medical-texts
                [of]="{
                    chronicDiseases: record.chronicDiseases,
                    currentMedications: record.currentMedications,
                    history: record.history,
                    notes: record.notes,
                }"></app-medical-texts>
            @for (visit of record.visits; track $index) {
                <section class="border-top pt-3 mt-3">
                    <h3 class="h6">{{ visit.date | day }}</h3>
                    @if (visit.isVoided) {
                        <p class="alert alert-warning">{{ 'VisitWasVoided' | localize: visit.voidReason }}</p>
                    }
                    <app-medical-texts [of]="visit"></app-medical-texts>
                </section>
            } @empty {
                <p class="text-muted mb-0">{{ 'NoVisitsOnDevice' | localize }}</p>
            }
        </div>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [AbpModalHeaderComponent, DayPipe, LocalizePipe, MedicalTextsComponent],
})
export class OfflineRecordDialogComponent {
    patientName: string;
    record: OfflineRecord;
    readonly bsModalRef = inject(BsModalRef);
}
