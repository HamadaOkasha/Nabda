import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { from } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { shrinkImage } from '@shared/helpers/shrink-image';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MedicalUploadServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

// Large enough to read a scan
const MAX_SIDE = 3000;
const SMALL_ENOUGH = 3 * 1024 * 1024;

@Component({
    templateUrl: './attachment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class AttachmentDialogComponent extends SetupDialog {
    patientId: number;
    /** None for a file that belongs to no visit. */
    visitId?: number;

    readonly file = signal<File | null>(null);
    readonly fileMissing = signal(false);
    title = '';

    private readonly uploads = inject(MedicalUploadServiceProxy);

    constructor(injector: Injector) {
        super(injector);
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

        // The generated client refuses undefined here. The server reads an empty text as none
        const visitId = this.visitId ?? ('' as unknown as number);
        this.submit(
            from(shrinkImage(file, MAX_SIDE, SMALL_ENOUGH)).pipe(
                switchMap((data) =>
                    this.uploads.attachment(this.patientId, visitId, this.title, { data, fileName: file.name })
                )
            )
        );
    }
}
