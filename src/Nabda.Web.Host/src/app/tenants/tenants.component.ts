import { ChangeDetectorRef, Component, Injector, ViewChild } from '@angular/core';
import { finalize } from 'rxjs/operators';
import { BsModalService, BsModalRef } from 'ngx-bootstrap/modal';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PagedListingComponentBase } from '@shared/paged-listing-component-base';
import { TenantServiceProxy, TenantDto, TenantDtoPagedResultDto } from '@shared/service-proxies/service-proxies';
import { CreateTenantDialogComponent } from './create-tenant/create-tenant-dialog.component';
import { EditTenantDialogComponent } from './edit-tenant/edit-tenant-dialog.component';
import { Table, TableModule } from 'primeng/table';
import { Observable } from 'rxjs';
import { PrimeTemplate } from 'primeng/api';
import { PaginatorModule } from 'primeng/paginator';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { SkeletonRowComponent } from '@shared/components/loader/skeleton-row.component';
import { TableStatusComponent } from '@shared/components/loader/table-status.component';
import { TableEmptyComponent } from '@shared/components/table-filter/table-empty.component';
import { TableFilterComponent } from '@shared/components/table-filter/table-filter.component';

@Component({
    templateUrl: './tenants.component.html',
    animations: [appModuleAnimation()],
    standalone: true,
    imports: [
        TableModule,
        PrimeTemplate,
        PaginatorModule,
        LocalizePipe,
        PulseLoaderComponent,
        SkeletonRowComponent,
        TableStatusComponent,
        TableFilterComponent,
        TableEmptyComponent,
    ],
})
export class TenantsComponent extends PagedListingComponentBase<TenantDto> {
    @ViewChild('dataTable', { static: true }) dataTable: Table;

    constructor(
        injector: Injector,
        private _tenantService: TenantServiceProxy,
        private _modalService: BsModalService,
        cd: ChangeDetectorRef
    ) {
        super(injector, cd);
    }

    delete(tenant: TenantDto): void {
        abp.message.confirm(this.l('TenantDeleteWarningMessage', tenant.name), undefined, (result: boolean) => {
            if (result) {
                this._tenantService
                    .delete(tenant.id)
                    .pipe(
                        finalize(() => {
                            abp.notify.success(this.l('SuccessfullyDeleted'));
                            this.refresh();
                        })
                    )
                    .subscribe(() => {});
            }
        });
    }

    createTenant(): void {
        this.showCreateOrEditTenantDialog();
    }

    editTenant(tenant: TenantDto): void {
        this.showCreateOrEditTenantDialog(tenant.id);
    }

    showCreateOrEditTenantDialog(id?: number): void {
        let createOrEditTenantDialog: BsModalRef;
        if (!id) {
            createOrEditTenantDialog = this._modalService.show(CreateTenantDialogComponent, {
                class: 'modal-lg',
            });
        } else {
            createOrEditTenantDialog = this._modalService.show(EditTenantDialogComponent, {
                class: 'modal-lg',
                initialState: {
                    id: id,
                },
            });
        }

        createOrEditTenantDialog.content.onSave.subscribe(() => {
            this.refresh();
        });
    }

    protected fetch(sorting: string, skip: number, max: number): Observable<TenantDtoPagedResultDto> {
        return this._tenantService.getAll(this.filters()['keyword'], this.activeFilter, sorting, max, skip);
    }
}
