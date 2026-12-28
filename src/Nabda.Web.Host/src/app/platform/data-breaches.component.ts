import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DataBreachDto,
    DataBreachDtoPagedResultDto,
    PrivacyServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { DataBreachDialogComponent } from './data-breach-dialog.component';

/** Leaks of personal data, with the times by which the law wants them reported. */
@Component({
    selector: 'app-data-breaches',
    templateUrl: './data-breaches.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class DataBreachesComponent extends PagedPage<DataBreachDto> {
    private readonly service = inject(PrivacyServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(breach?: DataBreachDto): void {
        this.dialogs.open(DataBreachDialogComponent, { breach }, () => this.reload());
    }

    protected fetch(max: number, skip: number): Observable<DataBreachDtoPagedResultDto> {
        return this.service.getBreaches(max, skip);
    }
}
