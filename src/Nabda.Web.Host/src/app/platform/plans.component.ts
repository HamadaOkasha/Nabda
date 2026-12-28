import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { forkJoin, Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PaymentInstructionsDto, PlanDto, PlanServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { PaymentInstructionsDialogComponent } from './payment-instructions-dialog.component';
import { PlanDialogComponent } from './plan-dialog.component';

interface Data {
    plans: PlanDto[];
    instructions: PaymentInstructionsDto;
}

@Component({
    templateUrl: './plans.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class PlansComponent extends LoadedPage<Data> {
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    private readonly service = inject(PlanServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(plan?: PlanDto): void {
        this.dialogs.open(PlanDialogComponent, { plan }, () => this.reload());
    }

    editInstructions({ textAr, textEn }: PaymentInstructionsDto): void {
        this.dialogs.open(PaymentInstructionsDialogComponent, { textAr, textEn }, () => this.reload());
    }

    protected load(): Observable<Data> {
        return forkJoin([this.service.getAll(), this.service.getPaymentInstructions()]).pipe(
            map(([plans, instructions]) => ({ plans: plans.items, instructions }))
        );
    }
}
