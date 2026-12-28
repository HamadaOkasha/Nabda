import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { Gender, PatientDetailsDto, PatientServiceProxy } from '@shared/service-proxies/service-proxies';
import { MedicalAttachmentsComponent } from '../medical/medical-attachments.component';
import { MedicalRecordComponent } from '../medical/medical-record.component';
import { MedicalVisitsComponent } from '../medical/medical-visits.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PatientDialogComponent } from './patient-dialog.component';

/** One patient of the clinic: who they are and, for those who may read it, the medical record. */
@Component({
    templateUrl: './patient.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        DayPipe,
        LocalizePipe,
        MedicalAttachmentsComponent,
        MedicalRecordComponent,
        MedicalVisitsComponent,
        PageStateComponent,
        RouterLink,
    ],
})
export class PatientComponent extends LoadedPage<PatientDetailsDto> {
    readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));
    readonly Gender = Gender;
    readonly canEdit = this.isGranted('Clinic.Patients.Edit');
    readonly canViewAppointments = this.isGranted('Clinic.Appointments.View');
    readonly canReadMedical = this.isGranted('Clinic.Medical.View');

    private readonly service = inject(PatientServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(): void {
        this.dialogs.open(PatientDialogComponent, { patient: this.data() }, () => this.reload());
    }

    protected load(): Observable<PatientDetailsDto> {
        return this.service.get(this.id);
    }
}
