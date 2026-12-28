import { ChangeDetectionStrategy, Component, computed, inject, Injector, signal } from '@angular/core';
import { takeUntilDestroyed, toObservable } from '@angular/core/rxjs-interop';
import { EMPTY } from 'rxjs';
import { catchError, switchMap } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { AppComponentBase } from '@shared/app-component-base';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { formatMonth, today } from '@shared/helpers/dates';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MonthlyReportDto, ReportServiceProxy } from '@shared/service-proxies/service-proxies';

const WARN_FROM = 0.8;

@Component({
    templateUrl: './monthly-report.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PulseLoaderComponent],
})
export class MonthlyReportComponent extends AppComponentBase {
    /** Months since year 0, so that going back from January is simple. */
    readonly thisMonth = this.monthOf(today());
    readonly month = signal(this.thisMonth);
    readonly report = signal<MonthlyReportDto | null>(null);
    readonly failed = signal(false);
    readonly title = computed(() => formatMonth(Math.floor(this.month() / 12), (this.month() % 12) + 1));
    readonly usedMessages = computed(() => {
        const report = this.report();
        return report?.messageAllowance ? report.messagesSent / report.messageAllowance : 0;
    });
    readonly isNearLimit = computed(() => this.usedMessages() >= WARN_FROM);

    private readonly attempt = signal(0);
    private readonly service = inject(ReportServiceProxy);

    constructor(injector: Injector) {
        super(injector);
        toObservable(computed(() => ({ month: this.month(), attempt: this.attempt() })))
            .pipe(
                switchMap(({ month }) => {
                    this.report.set(null);
                    this.failed.set(false);
                    return this.service.getMonth(Math.floor(month / 12), (month % 12) + 1).pipe(
                        catchError(() => {
                            this.failed.set(true);
                            return EMPTY;
                        })
                    );
                }),
                takeUntilDestroyed()
            )
            .subscribe((report) => this.report.set(report));
    }

    retry(): void {
        this.attempt.update((count) => count + 1);
    }

    private monthOf(day: string): number {
        return Number(day.slice(0, 4)) * 12 + Number(day.slice(5, 7)) - 1;
    }
}
