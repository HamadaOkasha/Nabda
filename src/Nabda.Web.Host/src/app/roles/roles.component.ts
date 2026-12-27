import { Component, Injector, ChangeDetectorRef, ViewChild } from '@angular/core';
import { finalize } from 'rxjs/operators';
import { BsModalRef, BsModalService } from 'ngx-bootstrap/modal';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PagedListingComponentBase } from '@shared/paged-listing-component-base';
import { RoleServiceProxy, RoleDto, RoleDtoPagedResultDto } from '@shared/service-proxies/service-proxies';
import { CreateRoleDialogComponent } from './create-role/create-role-dialog.component';
import { EditRoleDialogComponent } from './edit-role/edit-role-dialog.component';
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
    templateUrl: './roles.component.html',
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
export class RolesComponent extends PagedListingComponentBase<RoleDto> {
    @ViewChild('dataTable', { static: true }) dataTable: Table;

    protected override readonly filterKeys = ['keyword'];

    constructor(
        injector: Injector,
        private _rolesService: RoleServiceProxy,
        private _modalService: BsModalService,
        cd: ChangeDetectorRef
    ) {
        super(injector, cd);
    }

    delete(role: RoleDto): void {
        abp.message.confirm(this.l('RoleDeleteWarningMessage', role.displayName), undefined, (result: boolean) => {
            if (result) {
                this._rolesService
                    .delete(role.id)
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

    createRole(): void {
        this.showCreateOrEditRoleDialog();
    }

    editRole(role: RoleDto): void {
        this.showCreateOrEditRoleDialog(role.id);
    }

    showCreateOrEditRoleDialog(id?: number): void {
        let createOrEditRoleDialog: BsModalRef;
        if (!id) {
            createOrEditRoleDialog = this._modalService.show(CreateRoleDialogComponent, {
                class: 'modal-lg',
            });
        } else {
            createOrEditRoleDialog = this._modalService.show(EditRoleDialogComponent, {
                class: 'modal-lg',
                initialState: {
                    id: id,
                },
            });
        }

        createOrEditRoleDialog.content.onSave.subscribe(() => {
            this.refresh();
        });
    }

    protected fetch(sorting: string, skip: number, max: number): Observable<RoleDtoPagedResultDto> {
        return this._rolesService.getAll(this.filters()['keyword'], sorting, max, skip);
    }
}
