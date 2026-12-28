import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { daysBetween, today } from '@shared/helpers/dates';
import { LoadedPage } from '@shared/loaded-page';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicStage,
    SubscriptionDto,
    SubscriptionServiceProxy,
    UserType,
} from '@shared/service-proxies/service-proxies';
import { PaySubscriptionComponent } from '../payments/pay-subscription.component';

const WARN_DAYS = 7;

@Component({
    templateUrl: './subscription.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, LocalizePipe, PageStateComponent, PaySubscriptionComponent],
})
export class SubscriptionComponent extends LoadedPage<SubscriptionDto> {
    readonly ClinicStage = ClinicStage;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly isDoctor = this.appSession.user?.userType === UserType.Doctor;
    private readonly service = inject(SubscriptionServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    endsSoon(subscription: SubscriptionDto): boolean {
        return (
            subscription.stage === ClinicStage.Active &&
            !!subscription.periodEnd &&
            daysBetween(today(), subscription.periodEnd) <= WARN_DAYS
        );
    }

    protected load(): Observable<SubscriptionDto> {
        return this.service.get();
    }
}
