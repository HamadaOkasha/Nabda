import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MedicineDto } from '@shared/service-proxies/service-proxies';

/** Of the summary, or of a visit. */
interface MedicalTexts {
    allergies?: string;
    chronicDiseases?: string;
    currentMedications?: string;
    history?: string;
    complaint?: string;
    diagnosis?: string;
    treatment?: string;
    notes?: string;
    recommendations?: string;
    medicines?: MedicineDto[];
    recommendedFollowUpDate?: string;
}

const FIELDS: [keyof MedicalTexts, string][] = [
    ['allergies', 'Allergies'],
    ['chronicDiseases', 'ChronicDiseases'],
    ['currentMedications', 'CurrentMedications'],
    ['history', 'MedicalHistory'],
    ['complaint', 'Complaint'],
    ['diagnosis', 'Diagnosis'],
    ['treatment', 'Treatment'],
    ['notes', 'MedicalNotes'],
    ['recommendations', 'Recommendations'],
];

/** What was written, without the fields that were left empty. */
@Component({
    selector: 'app-medical-texts',
    template: `
        <dl class="facts facts-stacked">
            @for (field of written(); track field.label) {
                <div>
                    <dt>{{ field.label | localize }}</dt>
                    <dd>{{ field.text }}</dd>
                </div>
            }
            @if (of().medicines?.length) {
                <div>
                    <dt>{{ 'Medicines' | localize }}</dt>
                    <dd>
                        <ul class="medicines">
                            @for (medicine of of().medicines; track $index) {
                                <li>
                                    <strong>
                                        <bdi>{{ medicine.name }}</bdi>
                                    </strong>
                                    @if (medicine.instructions) {
                                        <div>{{ medicine.instructions }}</div>
                                    }
                                </li>
                            }
                        </ul>
                    </dd>
                </div>
            }
            @if (of().recommendedFollowUpDate) {
                <div>
                    <dt>{{ 'RecommendedFollowUpDate' | localize }}</dt>
                    <dd>{{ of().recommendedFollowUpDate | day }}</dd>
                </div>
            }
        </dl>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, LocalizePipe],
})
export class MedicalTextsComponent {
    readonly of = input.required<MedicalTexts>();
    readonly written = computed(() =>
        FIELDS.map(([key, label]) => ({ label, text: this.of()[key] as string })).filter(({ text }) => !!text)
    );
}
