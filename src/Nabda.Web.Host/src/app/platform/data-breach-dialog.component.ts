import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { fromEgyptInput, toEgyptInput } from '@shared/helpers/egypt-input';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { DataBreachDto, PrivacyServiceProxy, SaveDataBreachInput } from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

@Component({
    templateUrl: './data-breach-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class DataBreachDialogComponent extends SetupDialog implements OnInit {
    /** Null for a new one. */
    breach?: DataBreachDto;

    discoveredAt = '';
    affectedPeople: number | null = null;
    description = '';
    measures = '';
    authorityToldAt = '';
    peopleToldAt = '';
    isClosed = false;
    private readonly service = inject(PrivacyServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.breach) {
            const { discoveredAt, affectedPeople, description, measures } = this.breach;
            Object.assign(this, { affectedPeople, description, measures: measures ?? '' });
            this.discoveredAt = toEgyptInput(discoveredAt);
            this.authorityToldAt = toEgyptInput(this.breach.authorityToldAt);
            this.peopleToldAt = toEgyptInput(this.breach.peopleToldAt);
            this.isClosed = !!this.breach.closedAt;
        }
    }

    save(): void {
        const { affectedPeople, description, measures, isClosed } = this;
        this.submit(
            this.service.saveBreach(
                new SaveDataBreachInput({
                    id: this.breach?.id ?? 0,
                    discoveredAt: fromEgyptInput(this.discoveredAt),
                    affectedPeople: affectedPeople ?? undefined,
                    description,
                    measures,
                    authorityToldAt: fromEgyptInput(this.authorityToldAt),
                    peopleToldAt: fromEgyptInput(this.peopleToldAt),
                    isClosed,
                })
            )
        );
    }
}
