import { ChangeDetectionStrategy, Component, inject, Injector, input, output } from '@angular/core';
import { BsModalService } from 'ngx-bootstrap/modal';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    MedicalVisitDto,
    MedicalVisitDtoPagedResultDto,
    MedicalVisitServiceProxy,
    VoidMedicalVisitInput,
} from '@shared/service-proxies/service-proxies';
import { ReasonDialogComponent } from '../platform/reason-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { AttachmentDialogComponent } from './attachment-dialog.component';
import { MedicalTextsComponent } from './medical-texts.component';
import { MedicalVersionsDialogComponent } from './medical-versions-dialog.component';
import { VisitDialogComponent } from './visit-dialog.component';

/** What was written at each visit, the last first. */
@Component({
    selector: 'app-medical-visits',
    templateUrl: './medical-visits.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, LocalizePipe, MedicalTextsComponent, PageStateComponent, PaginatorModule],
})
export class MedicalVisitsComponent extends PagedPage<MedicalVisitDto> {
    readonly patientId = input.required<number>();
    /** A file was added to a visit. */
    readonly attached = output<void>();
    /** Also after a smaller plan: a visit of the wrong patient must not stay. */
    readonly canVoid = this.isGranted('Clinic.Medical.Edit');
    readonly canWrite = this.canVoid && this.feature.isEnabled('Nabda.MedicalRecords');
    readonly canAttach = this.canWrite && this.feature.isEnabled('Nabda.MedicalAttachments');

    private readonly service = inject(MedicalVisitServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly modals = inject(BsModalService);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(visit: MedicalVisitDto): void {
        this.dialogs.open(VisitDialogComponent, { appointmentId: visit.appointmentId }, () => this.reload());
    }

    attach(visit: MedicalVisitDto): void {
        this.dialogs.open(AttachmentDialogComponent, { patientId: this.patientId(), visitId: visit.id }, () =>
            this.attached.emit()
        );
    }

    remove(visit: MedicalVisitDto): void {
        this.dialogs.open(
            ReasonDialogComponent,
            {
                heading: this.l('VoidVisit'),
                hint: this.l('VoidVisitHint'),
                act: (reason) =>
                    this.service.void(
                        new VoidMedicalVisitInput({ id: visit.id, versionNumber: visit.versionNumber, reason })
                    ),
            },
            () => this.reload()
        );
    }

    showVersions(visit: MedicalVisitDto): void {
        this.modals.show(MedicalVersionsDialogComponent, {
            class: 'modal-lg',
            initialState: { source: this.service.getVersions(visit.id) },
        });
    }

    protected fetch(max: number, skip: number): Observable<MedicalVisitDtoPagedResultDto> {
        return this.service.getAll(this.patientId(), max, skip);
    }
}
