import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PlanDto, PlanServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PlanDialogComponent } from './plan-dialog.component';

@Component({
    templateUrl: './plans.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class PlansComponent extends LoadedPage<PlanDto[]> {
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    private readonly service = inject(PlanServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(plan?: PlanDto): void {
        this.dialogs.open(PlanDialogComponent, { plan }, () => this.reload());
    }

    protected load(): Observable<PlanDto[]> {
        return this.service.getAll().pipe(map((plans) => plans.items));
    }
}
