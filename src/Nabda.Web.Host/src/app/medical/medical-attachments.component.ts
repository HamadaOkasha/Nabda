import { ChangeDetectionStrategy, Component, inject, Injector, input } from '@angular/core';
import { Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DiscardMedicalAttachmentInput,
    MedicalAttachmentDto,
    MedicalAttachmentDtoListResultDto,
    MedicalAttachmentServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { ReasonDialogComponent } from '../platform/reason-dialog.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { AttachmentDialogComponent } from './attachment-dialog.component';

/** Test results, scans and other papers of a patient. */
@Component({
    selector: 'app-medical-attachments',
    templateUrl: './medical-attachments.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent],
})
export class MedicalAttachmentsComponent extends LoadedPage<MedicalAttachmentDtoListResultDto> {
    readonly patientId = input.required<number>();
    readonly mayWrite = this.isGranted('Clinic.Medical.Edit');
    readonly canWrite =
        this.mayWrite &&
        this.feature.isEnabled('Nabda.MedicalRecords') &&
        this.feature.isEnabled('Nabda.MedicalAttachments');

    private readonly service = inject(MedicalAttachmentServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly files = inject(StoredFiles);

    constructor(injector: Injector) {
        super(injector);
    }

    add(): void {
        this.dialogs.open(AttachmentDialogComponent, { patientId: this.patientId() }, () => this.reload());
    }

    download(file: MedicalAttachmentDto): void {
        this.run(this.files.download(file.fileId, file.title), () => {});
    }

    discard(file: MedicalAttachmentDto): void {
        this.dialogs.open(
            ReasonDialogComponent,
            {
                heading: this.l('DiscardMedicalFile'),
                hint: this.l('DiscardMedicalFileHint', file.title),
                act: (reason) => this.service.discard(new DiscardMedicalAttachmentInput({ id: file.id, reason })),
            },
            () => this.reload()
        );
    }

    protected load(): Observable<MedicalAttachmentDtoListResultDto> {
        return this.service.getAll(this.patientId());
    }
}
