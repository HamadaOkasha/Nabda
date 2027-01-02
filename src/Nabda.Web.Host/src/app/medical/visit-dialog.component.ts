import { afterNextRender, ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { addDays } from '@shared/helpers/dates';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentVisitDto,
    ISaveMedicalVisitInput,
    MedicalVisitServiceProxy,
    MedicineDto,
    SaveMedicalVisitInput,
} from '@shared/service-proxies/service-proxies';
import { MedicalTextsComponent } from './medical-texts.component';
import { TypedDialog } from './typed-dialog';

const MAX_MEDICINES = 30;

interface MedicineRow {
    key: number;
    name: string;
    instructions: string;
}

/** Writing about one appointment, with what matters about the patient on top. */
@Component({
    templateUrl: './visit-dialog.component.html',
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
export class VisitDialogComponent extends TypedDialog implements OnInit {
    appointmentId: number;

    readonly context = signal<AppointmentVisitDto | null>(null);
    readonly medicines = signal<MedicineRow[]>([]);
    readonly texts = { complaint: '', diagnosis: '', treatment: '', notes: '', recommendations: '' };
    readonly maxMedicines = MAX_MEDICINES;
    /** Before the medicines, and after them. */
    readonly fields = [
        { key: 'complaint', label: 'Complaint', max: 1000 },
        { key: 'diagnosis', label: 'Diagnosis', max: 4000 },
        { key: 'treatment', label: 'Treatment', max: 4000 },
        { key: 'notes', label: 'MedicalNotes', max: 4000 },
    ] as const;
    followUpDate = '';
    firstFollowUp = '';
    lastFollowUp = '';

    protected readonly load = injectDialogLoad();
    private nextKey = 0;
    private readonly renderer = inject(Injector);
    private readonly service = inject(MedicalVisitServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.service.getForAppointment(this.appointmentId), (context) => this.show(context));
    }

    addMedicine(): void {
        const row = this.rowOf();
        this.medicines.update((rows) => [...rows, row]);
        this.focus(`medicine-${row.key}`);
    }

    removeMedicine(row: MedicineRow): void {
        this.medicines.update((rows) => rows.filter((other) => other !== row));
        // The button that had the focus is gone
        this.focus('addMedicine');
    }

    /** If someone else saved meanwhile, the server refuses, and what was typed stays here to be copied. */
    save(): void {
        this.submit(
            this.service.save(new SaveMedicalVisitInput({ ...this.written(), appointmentId: this.appointmentId }))
        );
    }

    protected show(context: AppointmentVisitDto): void {
        const { visit } = context;
        for (const key of Object.keys(this.texts) as (keyof typeof this.texts)[]) {
            this.texts[key] = visit[key] ?? '';
        }
        this.medicines.set((visit.medicines ?? []).map((m) => this.rowOf(m)));
        this.followUpDate = visit.recommendedFollowUpDate ?? '';
        this.firstFollowUp = addDays(visit.date, 1);
        this.lastFollowUp = context.lastFollowUpDate;
        this.remember();
        this.context.set(context);
    }

    protected written(): Omit<ISaveMedicalVisitInput, 'appointmentId'> {
        return {
            ...this.texts,
            medicines: this.medicines().map(({ name, instructions }) => new MedicineDto({ name, instructions })),
            recommendedFollowUpDate: this.followUpDate || undefined,
            versionNumber: this.context().visit.versionNumber,
        };
    }

    protected typed(): string {
        const medicines = this.medicines().map(({ name, instructions }) => [name, instructions]);
        return JSON.stringify([this.texts, medicines, this.followUpDate || '']);
    }

    /** What is on the screen after the change that was just made. */
    private focus(id: string): void {
        afterNextRender({ read: () => document.getElementById(id)?.focus() }, { injector: this.renderer });
    }

    private rowOf(medicine?: MedicineDto): MedicineRow {
        return { key: this.nextKey++, name: medicine?.name ?? '', instructions: medicine?.instructions ?? '' };
    }
}
