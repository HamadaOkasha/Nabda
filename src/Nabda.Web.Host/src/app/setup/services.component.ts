import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { forkJoin, Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { ConfirmedChange } from '@shared/confirmed-change';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BranchServiceProxy,
    ConfirmChangeDto,
    EntityDto,
    ServiceDto,
    ServiceServiceProxy,
    ServiceType,
} from '@shared/service-proxies/service-proxies';
import { FollowUpPolicyDialogComponent } from './follow-up-policy-dialog.component';
import { ServiceDialogComponent } from './service-dialog.component';
import { SetupDialogs } from './setup-dialogs.service';

interface Data {
    services: ServiceDto[];
    branches: BranchDto[];
}

@Component({
    templateUrl: './services.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class ServicesComponent extends LoadedPage<Data> {
    readonly ServiceType = ServiceType;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    private readonly service = inject(ServiceServiceProxy);
    private readonly branches = inject(BranchServiceProxy);
    private readonly confirmed = inject(ConfirmedChange);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    nameOf(service: ServiceDto): string {
        return this.isArabic ? service.nameAr : service.nameEn || service.nameAr;
    }

    branchesOf(service: ServiceDto): string {
        const names = this.data()
            .branches.filter((branch) => service.branchIds.includes(branch.id))
            .map((branch) => branch.name);
        return new Intl.ListFormat(this.isArabic ? 'ar' : 'en').format(names);
    }

    edit(service?: ServiceDto): void {
        this.dialogs.open(ServiceDialogComponent, { service, branches: this.data().branches }, () => this.reload());
    }

    editFollowUps(service: ServiceDto): void {
        this.dialogs.open(
            FollowUpPolicyDialogComponent,
            { service, name: this.nameOf(service), branches: this.data().branches },
            () => {}
        );
    }

    setActive({ id }: ServiceDto, isActive: boolean): void {
        this.run(
            isActive
                ? this.service.activate(new EntityDto({ id }))
                : this.confirmed.save((confirmedAppointmentCount) =>
                      this.service.deactivate(new ConfirmChangeDto({ id, confirmedAppointmentCount }))
                  )
        );
    }

    remove(service: ServiceDto): void {
        this.ask('DeleteQuestion', this.nameOf(service), () =>
            this.run(this.service.delete(service.id), 'SuccessfullyDeleted')
        );
    }

    protected load(): Observable<Data> {
        return forkJoin([this.service.getAll(100, 0), this.branches.getAll(100, 0)]).pipe(
            map(([services, branches]) => ({ services: services.items, branches: branches.items }))
        );
    }
}
