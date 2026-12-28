import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { addYears, today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    Gender,
    PatientDetailsDto,
    PatientServiceProxy,
    UpdatePatientDto,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

// PatientAge.Max on the server
const OLDEST = 130;

/** The clinic's own details of a patient. The mobile number belongs to the patient and stays. */
@Component({
    templateUrl: './patient-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class PatientDialogComponent extends SetupDialog implements OnInit {
    patient: PatientDetailsDto;

    readonly Gender = Gender;
    readonly genders = [Gender.Male, Gender.Female];
    readonly today = today();
    readonly earliest = addYears(this.today, -OLDEST);
    input: Omit<Partial<UpdatePatientDto>, 'init' | 'toJSON' | 'clone'> = {};
    private readonly service = inject(PatientServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.input = { ...this.patient, gender: this.patient.gender ?? null };
    }

    save(): void {
        // A cleared date is an empty text, which the server cannot read
        const dateOfBirth = this.input.dateOfBirth || undefined;
        this.submit(this.service.update(UpdatePatientDto.fromJS({ ...this.input, dateOfBirth })));
    }
}
