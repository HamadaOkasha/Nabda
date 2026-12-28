import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { EmergencyAbsenceServiceProxy, EndEmergencyAbsenceDto } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';
import { toApiTime } from '../setup/week';

/** The doctor comes back sooner than expected. */
@Component({
    templateUrl: './shorten-absence-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ShortenAbsenceDialogComponent extends SetupDialog {
    id: number;

    readonly today = today();
    toDate = '';
    toTime = '';

    private readonly service = inject(EmergencyAbsenceServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.submit(
            this.service.end(
                new EndEmergencyAbsenceDto({
                    id: this.id,
                    toDate: this.toDate,
                    toTime: this.toTime ? toApiTime(this.toTime) : undefined,
                })
            )
        );
    }
}
