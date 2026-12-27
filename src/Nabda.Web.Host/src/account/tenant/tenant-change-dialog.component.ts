import { Component, Injector, ChangeDetectorRef } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { AccountServiceProxy } from '@shared/service-proxies/service-proxies';
import { AppTenantAvailabilityState } from '@shared/AppEnums';
import { IsTenantAvailableInput, IsTenantAvailableOutput } from '@shared/service-proxies/service-proxies';
import { AbpModalHeaderComponent } from '../../shared/components/modal/abp-modal-header.component';
import { AbpModalFooterComponent } from '../../shared/components/modal/abp-modal-footer.component';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { FORM_IMPORTS } from '@shared/forms/form-imports';

@Component({
    templateUrl: './tenant-change-dialog.component.html',
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class TenantChangeDialogComponent extends AppComponentBase {
    saving = false;
    readonly tenancyNameValidationErrors = [{ name: 'pattern', localizationKey: 'InvalidTenancyName' }];
    tenancyName = '';

    constructor(
        injector: Injector,
        private _accountService: AccountServiceProxy,
        public bsModalRef: BsModalRef,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    save(): void {
        if (!this.tenancyName) {
            abp.multiTenancy.setTenantIdCookie(undefined);
            this.bsModalRef.hide();
            location.reload();
            return;
        }

        const input = new IsTenantAvailableInput();
        input.tenancyName = this.tenancyName;

        this.saving = true;
        this._accountService.isTenantAvailable(input).subscribe(
            (result: IsTenantAvailableOutput) => {
                switch (result.state) {
                    case AppTenantAvailabilityState.Available:
                        abp.multiTenancy.setTenantIdCookie(result.tenantId);
                        location.reload();
                        return;
                    case AppTenantAvailabilityState.InActive:
                        this.message.warn(this.l('TenantIsNotActive', this.tenancyName));
                        break;
                    case AppTenantAvailabilityState.NotFound:
                        this.message.warn(this.l('ThereIsNoTenantDefinedWithName{0}', this.tenancyName));
                        break;
                }
                this.saving = false;
                this.cd.markForCheck();
            },
            () => {
                this.saving = false;
                this.cd.markForCheck();
            }
        );
    }
}
