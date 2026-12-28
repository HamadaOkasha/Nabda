import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { Int64EntityDto, StaffDto, StaffListDto, StaffServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from './setup-dialogs.service';
import { StaffDialogComponent } from './staff-dialog.component';
import { StaffPasswordDialogComponent } from './staff-password-dialog.component';

@Component({
    templateUrl: './staff.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class StaffComponent extends LoadedPage<StaffListDto> {
    readonly active = computed(() => (this.data()?.items ?? []).filter((person) => person.isActive).length);
    private readonly service = inject(StaffServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(person?: StaffDto): void {
        this.dialogs.open(StaffDialogComponent, { person, grantable: this.data().grantablePermissions }, () =>
            this.reload()
        );
    }

    setPassword(person: StaffDto): void {
        this.dialogs.open(StaffPasswordDialogComponent, { person }, () => this.reload());
    }

    setActive({ id, name }: StaffDto, isActive: boolean): void {
        const input = new Int64EntityDto({ id });
        if (isActive) {
            this.run(this.service.activate(input));
        } else {
            this.ask('DeactivateStaffQuestion', name, () => this.run(this.service.deactivate(input)));
        }
    }

    unlock({ id }: StaffDto): void {
        this.run(this.service.unlock(new Int64EntityDto({ id })));
    }

    remove({ id, name }: StaffDto): void {
        this.ask('DeleteQuestion', name, () => this.run(this.service.delete(id), 'SuccessfullyDeleted'));
    }

    protected load(): Observable<StaffListDto> {
        return this.service.getAll();
    }
}
