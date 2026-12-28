import { ChangeDetectionStrategy, Component, computed, inject, Injector, input } from '@angular/core';
import { BsModalService } from 'ngx-bootstrap/modal';
import { Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MedicalRecordDto, MedicalRecordServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { MedicalRecordDialogComponent } from './medical-record-dialog.component';
import { MedicalTextsComponent } from './medical-texts.component';
import { MedicalVersionsDialogComponent } from './medical-versions-dialog.component';

/** What stays true between visits. Allergies come first, and stand out. */
@Component({
    selector: 'app-medical-record',
    templateUrl: './medical-record.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, MedicalTextsComponent, PageStateComponent],
})
export class MedicalRecordComponent extends LoadedPage<MedicalRecordDto> {
    readonly patientId = input.required<number>();
    /** Allergies have their own place. */
    readonly rest = computed(() => ({ ...this.data(), allergies: undefined }));
    readonly hasRest = computed(() => {
        const { history, chronicDiseases, currentMedications, notes } = this.rest();
        return !!(history || chronicDiseases || currentMedications || notes);
    });
    readonly mayWrite = this.isGranted('Clinic.Medical.Edit');
    readonly canWrite = this.mayWrite && this.feature.isEnabled('Nabda.MedicalRecords');

    private readonly service = inject(MedicalRecordServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly modals = inject(BsModalService);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(): void {
        this.dialogs.open(MedicalRecordDialogComponent, { patientId: this.patientId(), record: this.data() }, () =>
            this.reload()
        );
    }

    showVersions(): void {
        this.modals.show(MedicalVersionsDialogComponent, {
            class: 'modal-lg',
            initialState: { source: this.service.getVersions(this.patientId()) },
        });
    }

    protected load(): Observable<MedicalRecordDto> {
        return this.service.get(this.patientId());
    }
}
