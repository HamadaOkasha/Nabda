import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { Router } from '@angular/router';
import { forkJoin, from, Observable } from 'rxjs';
import { map, switchMap, tap } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { StoredPhotoComponent } from '@shared/components/page/stored-photo.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { shrinkImage } from '@shared/helpers/shrink-image';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AcceptAgreementInput,
    AgreementDto,
    ApplicationStatus,
    DoctorApplicationDto,
    DoctorApplicationServiceProxy,
    DoctorDocumentDto,
    DoctorTitle,
    DoctorUploadServiceProxy,
    DocumentStatus,
    DocumentType,
    ProfileChangeStatus,
    PublicSpecialtyDto,
    SpecialtyServiceProxy,
    UpdateDoctorProfileInput,
} from '@shared/service-proxies/service-proxies';
import { StoredFiles } from '@shared/stored-files';
import { PaySubscriptionComponent } from '../payments/pay-subscription.component';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { DOCUMENT_BADGES } from './document-badges';
import { DocumentDialogComponent } from './document-dialog.component';
import { ProfileChangeDialogComponent } from './profile-change-dialog.component';

interface Data {
    application: DoctorApplicationDto;
    specialties: PublicSpecialtyDto[];
    agreement: AgreementDto;
}

const PHOTO_SIDE = 800;
const PHOTO_BYTES = 200 * 1024;
const TYPES = [
    DocumentType.PracticeLicense,
    DocumentType.SyndicateCard,
    DocumentType.GraduationCertificate,
    DocumentType.SpecialtyCertificate,
];

/** What the doctor tells patients and the platform: details, documents, and the request to be published. */
@Component({
    templateUrl: './application.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        DayPipe,
        InstantPipe,
        LocalizePipe,
        PageStateComponent,
        PaySubscriptionComponent,
        StoredPhotoComponent,
    ],
})
export class ApplicationComponent extends LoadedPage<Data> {
    readonly ApplicationStatus = ApplicationStatus;
    readonly DocumentStatus = DocumentStatus;
    readonly DocumentType = DocumentType;
    readonly DoctorTitle = DoctorTitle;
    readonly ProfileChangeStatus = ProfileChangeStatus;
    readonly titles = [DoctorTitle.Specialist, DoctorTitle.Consultant];
    readonly documentTypes = TYPES;
    readonly documentBadges = DOCUMENT_BADGES;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    /** Kept apart from what is loaded, so that an upload never undoes what is being typed. */
    readonly profile = signal<UpdateDoctorProfileInput | null>(null);

    private readonly service = inject(DoctorApplicationServiceProxy);
    private readonly uploads = inject(DoctorUploadServiceProxy);
    private readonly specialties = inject(SpecialtyServiceProxy);
    private readonly files = inject(StoredFiles);
    private readonly dialogs = inject(SetupDialogs);
    private readonly router = inject(Router);

    constructor(injector: Injector) {
        super(injector);
    }

    isPublished(application: DoctorApplicationDto): boolean {
        return ![ApplicationStatus.Draft, ApplicationStatus.LicenseReview, ApplicationStatus.LicenseRejected].includes(
            application.status
        );
    }

    canAskToPublish(application: DoctorApplicationDto): boolean {
        return [ApplicationStatus.Draft, ApplicationStatus.LicenseRejected].includes(application.status);
    }

    canPay(application: DoctorApplicationDto): boolean {
        return [ApplicationStatus.Published, ApplicationStatus.PaymentUnderReview].includes(application.status);
    }

    nameOf(specialtyId: number): string {
        const specialty = this.data().specialties.find((s) => s.id === specialtyId);
        return this.isArabic ? specialty?.nameAr : specialty?.nameEn || specialty?.nameAr;
    }

    /** The last one, and the one that is still in force while the last waits. */
    documentsOf(type: DocumentType): DoctorDocumentDto[] {
        return this.data()
            .application.documents.filter((document) => document.type === type)
            .filter((document, i) => i === 0 || document.status === DocumentStatus.Accepted);
    }

    goTo(requirement: string): void {
        if (requirement === 'PublishedBranch') {
            this.router.navigate(['/app/setup/branches']);
            return;
        }
        const section = { FullName: 'details', Specialty: 'details', DataProcessingAgreement: 'agreement' };
        document.getElementById(section[requirement] ?? 'documents')?.scrollIntoView({ behavior: 'smooth' });
    }

    saveProfile(): void {
        const profile = this.profile();
        this.saveForm(
            this.service.updateProfile(
                new UpdateDoctorProfileInput({
                    ...profile,
                    requestedTitle: profile.requestedTitle ?? undefined,
                    yearsOfExperience: profile.yearsOfExperience ?? undefined,
                    qualifications: profile.qualifications || undefined,
                    bio: profile.bio || undefined,
                    contactEmail: profile.contactEmail || undefined,
                })
            )
        );
    }

    changePhoto(input: HTMLInputElement): void {
        const file = input.files[0];
        // The same file can be chosen again after an error
        input.value = '';
        if (file) {
            this.run(
                from(shrinkImage(file, PHOTO_SIDE, PHOTO_BYTES)).pipe(
                    switchMap((data) => this.uploads.photo({ data, fileName: 'photo' }))
                )
            );
        }
    }

    removePhoto(): void {
        this.run(this.service.removePhoto());
    }

    upload(type: DocumentType): void {
        this.dialogs.open(DocumentDialogComponent, { type }, () => this.reload());
    }

    download(document: DoctorDocumentDto): void {
        this.files.download(document.fileId, this.l('DocumentType_' + DocumentType[document.type])).subscribe({
            error: () => this.notify.error(this.l('LoadFailed')),
        });
    }

    acceptAgreement(): void {
        this.run(this.service.acceptAgreement(new AcceptAgreementInput({ version: this.data().agreement.version })));
    }

    requestPublish(): void {
        // Something may have gone missing since the page was loaded, such as the only branch
        this.run(this.service.requestPublish(), ({ submitted }) =>
            submitted ? this.notify.success(this.l('ApplicationSent')) : this.message.warn(this.l('ApplicationNotSent'))
        );
    }

    askForChange(): void {
        const { application, specialties } = this.data();
        this.dialogs.open(ProfileChangeDialogComponent, { application, specialties }, () => this.reload());
    }

    cancelChange(): void {
        this.run(this.service.cancelProfileChange());
    }

    protected load(): Observable<Data> {
        return forkJoin([this.service.get(), this.specialties.getActiveList(), this.service.getAgreement()]).pipe(
            map(([application, specialties, agreement]) => ({
                application,
                specialties: specialties.items,
                agreement,
            })),
            tap(({ application }) => {
                const { fullName, specialtyId } = application;
                const reviewed = { fullName, specialtyId, requestedTitle: application.requestedTitle ?? null };
                if (!this.profile()) {
                    this.profile.set(UpdateDoctorProfileInput.fromJS({ ...application, ...reviewed }));
                } else if (this.isPublished(application)) {
                    // Not typed here any more: they change when the platform accepts a request
                    this.profile.update((typed) => UpdateDoctorProfileInput.fromJS({ ...typed, ...reviewed }));
                }
            })
        );
    }
}
