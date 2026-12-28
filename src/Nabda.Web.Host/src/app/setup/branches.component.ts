import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { ConfirmedChange } from '@shared/confirmed-change';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BranchInactiveReason,
    BranchServiceProxy,
    ConfirmChangeDto,
    EntityDto,
} from '@shared/service-proxies/service-proxies';
import { BranchDialogComponent } from './branch-dialog.component';
import { SetupDialogs } from './setup-dialogs.service';

@Component({
    templateUrl: './branches.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class BranchesComponent extends LoadedPage<BranchDto[]> {
    readonly BranchInactiveReason = BranchInactiveReason;
    private readonly service = inject(BranchServiceProxy);
    private readonly confirmed = inject(ConfirmedChange);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(branch?: BranchDto): void {
        this.dialogs.open(BranchDialogComponent, { branch }, () => this.reload());
    }

    setPublished({ id }: BranchDto, isPublished: boolean): void {
        this.run(
            isPublished
                ? this.service.publish(new EntityDto({ id }))
                : this.confirmed.save((confirmedAppointmentCount) =>
                      this.service.unpublish(new ConfirmChangeDto({ id, confirmedAppointmentCount }))
                  )
        );
    }

    setActive({ id }: BranchDto, isActive: boolean): void {
        this.run(
            isActive
                ? this.service.resume(new EntityDto({ id }))
                : this.confirmed.save((confirmedAppointmentCount) =>
                      this.service.pause(new ConfirmChangeDto({ id, confirmedAppointmentCount }))
                  )
        );
    }

    remove(branch: BranchDto): void {
        this.ask('DeleteQuestion', branch.name, () => this.run(this.service.delete(branch.id), 'SuccessfullyDeleted'));
    }

    protected load(): Observable<BranchDto[]> {
        return this.service.getAll(100, 0).pipe(map((result) => result.items));
    }
}
