import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { formatMonth, today } from '@shared/helpers/dates';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    PlatformPaymentMethod,
    RevenueReportDto,
    RevenueReportServiceProxy,
} from '@shared/service-proxies/service-proxies';

/** What the doctors paid to Nabda in one year. */
@Component({
    templateUrl: './revenue.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class RevenueComponent extends LoadedPage<RevenueReportDto> {
    readonly PlatformPaymentMethod = PlatformPaymentMethod;
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly thisYear = +today().slice(0, 4);
    readonly year = signal(this.thisYear);

    private readonly service = inject(RevenueReportServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    show(year: number): void {
        this.year.set(year);
        this.data.set(null);
        this.reload();
    }

    nameOf(month: number): string {
        return formatMonth(this.year(), month);
    }

    protected load(): Observable<RevenueReportDto> {
        return this.service.get(this.year());
    }
}
