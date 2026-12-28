import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { from } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { shrinkImage } from '@shared/helpers/shrink-image';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { DoctorUploadServiceProxy, DocumentType } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

// Large enough to read the small print
const MAX_SIDE = 2400;
const SMALL_ENOUGH = 1024 * 1024;

@Component({
    templateUrl: './document-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class DocumentDialogComponent extends SetupDialog implements OnInit {
    type: DocumentType;

    readonly today = today();
    readonly file = signal<File | null>(null);
    readonly fileMissing = signal(false);
    number = '';
    expiryDate = '';
    title: string;
    needsNumber: boolean;

    private readonly uploads = inject(DoctorUploadServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.title = 'DocumentType_' + DocumentType[this.type];
        this.needsNumber = this.type === DocumentType.PracticeLicense || this.type === DocumentType.SyndicateCard;
    }

    choose(input: HTMLInputElement): void {
        if (input.files.length) {
            this.file.set(input.files[0]);
            this.fileMissing.set(false);
        }
    }

    save(): void {
        const file = this.file();
        this.fileMissing.set(!file);
        if (!file) {
            return;
        }

        this.submit(
            from(shrinkImage(file, MAX_SIDE, SMALL_ENOUGH)).pipe(
                switchMap((data) =>
                    // The generated client refuses undefined here. The server reads an empty text as none
                    this.uploads.document(this.type, this.number, this.expiryDate ?? '', {
                        data,
                        fileName: file.name,
                    })
                )
            )
        );
    }
}
