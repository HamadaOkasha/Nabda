import { ChangeDetectionStrategy, Component, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { GeoLevel } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

export interface NameInput {
    nameAr: string;
    nameEn: string;
    sortOrder: number;
    level?: GeoLevel;
}

/** A specialty or an area: little more than a name in two languages. */
@Component({
    templateUrl: './name-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class NameDialogComponent extends SetupDialog {
    heading = '';
    hasOrder = false;
    /** For a new area in a place that has areas of more than one kind. */
    levels: GeoLevel[] = [];
    input: NameInput;
    act: (input: NameInput) => Observable<unknown>;

    readonly GeoLevel = GeoLevel;

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.submit(this.act({ ...this.input, sortOrder: this.input.sortOrder ?? 0 }));
    }
}
