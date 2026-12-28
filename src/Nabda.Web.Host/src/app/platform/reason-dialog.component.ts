import { ChangeDetectionStrategy, Component, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { DocumentType, ReviewDocumentDto } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Refusing or stopping something. The doctor reads the reason. */
@Component({
    templateUrl: './reason-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ReasonDialogComponent extends SetupDialog {
    heading = '';
    hint = '';
    /** Those that the doctor can be asked to upload again. */
    documents: ReviewDocumentDto[] = [];
    act: (reason: string, documentIds: number[]) => Observable<void>;

    readonly DocumentType = DocumentType;
    reason = '';
    private readonly documentIds = new Set<number>();

    constructor(injector: Injector) {
        super(injector);
    }

    toggle(id: number): void {
        if (!this.documentIds.delete(id)) {
            this.documentIds.add(id);
        }
    }

    save(): void {
        this.submit(this.act(this.reason, [...this.documentIds]));
    }
}
