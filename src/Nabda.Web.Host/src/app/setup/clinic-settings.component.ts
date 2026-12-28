import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { ClinicSettingsDto, ClinicSettingsServiceProxy } from '@shared/service-proxies/service-proxies';
import { PaymentAccountsComponent } from '../payments/payment-accounts.component';

@Component({
    templateUrl: './clinic-settings.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe, PageStateComponent, PaymentAccountsComponent],
})
export class ClinicSettingsComponent extends LoadedPage<ClinicSettingsDto> {
    private readonly service = inject(ClinicSettingsServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.saveForm(this.service.update(this.data()));
    }

    protected load(): Observable<ClinicSettingsDto> {
        return this.service.get();
    }
}
