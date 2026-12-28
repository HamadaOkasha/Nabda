import { ChangeDetectorRef, Component, Injector, ViewChild, signal } from '@angular/core';
import { BsModalService, BsModalRef } from 'ngx-bootstrap/modal';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PagedListingComponentBase } from 'shared/paged-listing-component-base';
import {
    UserServiceProxy,
    UserDto,
    UserDtoPagedResultDto,
    UnlockUserDto,
    RoleDto,
} from '@shared/service-proxies/service-proxies';
import { CreateUserDialogComponent } from './create-user/create-user-dialog.component';
import { EditUserDialogComponent } from './edit-user/edit-user-dialog.component';
import { ResetPasswordDialogComponent } from './reset-password/reset-password.component';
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
    templateUrl: './users.component.html',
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
export class UsersComponent extends PagedListingComponentBase<UserDto> {
    @ViewChild('dataTable', { static: true }) dataTable: Table;

    /** null until loaded */
    readonly roles = signal<RoleDto[] | null>(null);
    protected override readonly filterKeys = ['keyword', 'active', 'role'];

    constructor(
        injector: Injector,
        private _userService: UserServiceProxy,
        private _modalService: BsModalService,
        cd: ChangeDetectorRef
    ) {
        super(injector, cd);
    }

    override ngOnInit(): void {
        super.ngOnInit();
        this._userService.getRoles().subscribe((result) => {
            this.roles.set(result.items);
            const role = this.filters()['role'];
            if (role && !this.sanitise('role', role)) {
                this.setFilter({ role: '' });
            }
        });
    }

    createUser(): void {
        this.showCreateOrEditUserDialog();
    }

    editUser(user: UserDto): void {
        this.showCreateOrEditUserDialog(user.id);
    }

    public resetPassword(user: UserDto): void {
        this.showResetPasswordUserDialog(user.id);
    }

    delete(user: UserDto): void {
        abp.message.confirm(this.l('UserDeleteWarningMessage', user.fullName), undefined, (result: boolean) => {
            if (result) {
                this._userService.delete(user.id).subscribe(() => {
                    abp.notify.success(this.l('SuccessfullyDeleted'));
                    this.refresh();
                });
            }
        });
    }

    unlock(user: UserDto): void {
        const input = new UnlockUserDto({ userId: user.id, tenantId: this.appSession.tenantId ?? undefined });
        this._userService.unlock(input).subscribe(() => abp.notify.success(this.l('UserUnlocked', user.fullName)));
    }

    protected override sanitise(key: string, value: string): string | null {
        if (key !== 'role') {
            return super.sanitise(key, value);
        }
        const roles = this.roles();
        const known = roles ? roles.some((role) => '' + role.id === value) : /^[1-9]\d{0,8}$/.test(value);
        return known ? value : null;
    }

    protected fetch(sorting: string, skip: number, max: number): Observable<UserDtoPagedResultDto> {
        return this._userService.getAll(
            this.filters()['keyword'],
            this.activeFilter,
            Number(this.filters()['role']) || undefined,
            sorting,
            max,
            skip
        );
    }

    private showResetPasswordUserDialog(id?: number): void {
        this._modalService.show(ResetPasswordDialogComponent, {
            class: 'modal-lg',
            initialState: {
                id: id,
            },
        });
    }

    private showCreateOrEditUserDialog(id?: number): void {
        let createOrEditUserDialog: BsModalRef;
        if (!id) {
            createOrEditUserDialog = this._modalService.show(CreateUserDialogComponent, {
                class: 'modal-lg',
            });
        } else {
            createOrEditUserDialog = this._modalService.show(EditUserDialogComponent, {
                class: 'modal-lg',
                initialState: {
                    id: id,
                },
            });
        }

        createOrEditUserDialog.content.onSave.subscribe(() => {
            this.refresh();
        });
    }
}
