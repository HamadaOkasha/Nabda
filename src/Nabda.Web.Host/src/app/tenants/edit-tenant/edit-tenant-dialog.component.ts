import { Component, Injector, OnInit, Output, EventEmitter, ChangeDetectorRef } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AppComponentBase } from '@shared/app-component-base';
import { TenantServiceProxy, TenantDto } from '@shared/service-proxies/service-proxies';
import { FormsModule } from '@angular/forms';
import { AbpModalHeaderComponent } from '../../../shared/components/modal/abp-modal-header.component';
import { AbpValidationSummaryComponent } from '../../../shared/components/validation/abp-validation.summary.component';
import { AbpModalFooterComponent } from '../../../shared/components/modal/abp-modal-footer.component';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';

@Component({
    templateUrl: 'edit-tenant-dialog.component.html',
    standalone: true,
    imports: [
        FormsModule,
        AbpModalHeaderComponent,
        AbpValidationSummaryComponent,
        AbpModalFooterComponent,
        LocalizePipe,
        PulseLoaderComponent,
    ],
})
export class EditTenantDialogComponent extends AppComponentBase implements OnInit {
    @Output() onSave = new EventEmitter<any>();

    saving = false;
    loading = true;
    tenant: TenantDto = new TenantDto();
    id: number;
    private load = injectDialogLoad();

    constructor(
        injector: Injector,
        public _tenantService: TenantServiceProxy,
        public bsModalRef: BsModalRef,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this._tenantService.get(this.id), (result: TenantDto) => {
            this.tenant = result;
            this.loading = false;
            this.cd.detectChanges();
        });
    }

    save(): void {
        this.saving = true;

        this._tenantService.update(this.tenant).subscribe(
            () => {
                this.notify.info(this.l('SavedSuccessfully'));
                this.bsModalRef.hide();
                this.onSave.emit();
            },
            () => {
                this.saving = false;
                this.cd.markForCheck();
            }
        );
    }
}
