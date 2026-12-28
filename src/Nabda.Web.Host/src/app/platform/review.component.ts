import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { StoredPhotoComponent } from '@shared/components/page/stored-photo.component';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AcceptApplicationInput,
    AcceptReviewInput,
    ApplicationStatus,
    DoctorReviewDto,
    DoctorReviewServiceProxy,
    DoctorTitle,
    DocumentStatus,
    DocumentType,
    Int64EntityDto,
    RejectApplicationInput,
    RejectDocumentInput,
    RejectReviewInput,
    ReviewDocumentDto,
    ReviewProfileChangeDto,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { DOCUMENT_BADGES } from '../application/document-badges';
import { ReasonDialogComponent } from './reason-dialog.component';

/** What a doctor has sent, and the decision about it. */
@Component({
    templateUrl: './review.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent, RouterLink, StoredPhotoComponent],
})
export class ReviewComponent extends LoadedPage<DoctorReviewDto> {
    readonly ApplicationStatus = ApplicationStatus;
    readonly DoctorTitle = DoctorTitle;
    readonly DocumentStatus = DocumentStatus;
    readonly DocumentType = DocumentType;
    readonly documentBadges = DOCUMENT_BADGES;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    private readonly id = Number(inject(ActivatedRoute).snapshot.paramMap.get('id'));
    private readonly router = inject(Router);
    private readonly service = inject(DoctorReviewServiceProxy);
    private readonly files = inject(StoredFiles);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    download(document: ReviewDocumentDto): void {
        this.files.download(document.fileId, this.l('DocumentType_' + DocumentType[document.type])).subscribe({
            error: () => this.notify.error(this.l('LoadFailed')),
        });
    }

    accept(): void {
        const { doctorName, rowVersion } = this.data();
        this.ask('AcceptApplicationQuestion', doctorName, () =>
            this.run(this.service.acceptApplication(new AcceptApplicationInput({ id: this.id, rowVersion })))
        );
    }

    reject(): void {
        const { documents, rowVersion } = this.data();
        this.refuse(
            'RejectApplication',
            (reason, documentIds) =>
                this.service.rejectApplication(
                    new RejectApplicationInput({ id: this.id, rowVersion, reason, documentIds })
                ),
            // It is the doctor's again, and cannot be read here until it is sent back
            () => this.router.navigate(['/app/platform/reviews']),
            documents.filter((document) => document.status === DocumentStatus.Pending)
        );
    }

    acceptDocument({ id }: ReviewDocumentDto): void {
        this.run(this.service.acceptDocument(new Int64EntityDto({ id })));
    }

    rejectDocument({ id }: ReviewDocumentDto): void {
        this.refuse('RejectDocument', (reason) => this.service.rejectDocument(new RejectDocumentInput({ id, reason })));
    }

    acceptChange({ id, rowVersion }: ReviewProfileChangeDto): void {
        this.run(this.service.acceptProfileChange(new AcceptReviewInput({ id, rowVersion })));
    }

    rejectChange({ id, rowVersion }: ReviewProfileChangeDto): void {
        this.refuse('RejectChange', (reason) =>
            this.service.rejectProfileChange(new RejectReviewInput({ id, rowVersion, reason }))
        );
    }

    protected load(): Observable<DoctorReviewDto> {
        return this.service.get(this.id);
    }

    private refuse(
        heading: string,
        act: ReasonDialogComponent['act'],
        done: () => void = () => this.reload(),
        documents: ReviewDocumentDto[] = []
    ): void {
        let next = () => this.reload();
        const initialState = { heading: this.l(heading), hint: this.l('DoctorReadsReason'), documents, act };
        // Loaded again when it failed too, because the doctor may have changed something meanwhile
        this.dialogs.open(ReasonDialogComponent, initialState, () => (next = done)).onHidden.subscribe(() => next());
    }
}
