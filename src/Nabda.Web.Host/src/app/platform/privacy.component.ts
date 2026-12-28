import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe, InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    PersonalDataRequestDto,
    PersonalDataRequestDtoPagedResultDto,
    PersonalDataRequestKind,
    PrivacyServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { DataBreachesComponent } from './data-breaches.component';
import { DataRequestDialogComponent } from './data-request-dialog.component';

/** What people ask about their own data, and the record of leaks. */
@Component({
    templateUrl: './privacy.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DataBreachesComponent, DayPipe, InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class PrivacyComponent extends PagedPage<PersonalDataRequestDto> {
    readonly PersonalDataRequestKind = PersonalDataRequestKind;
    readonly closed = signal(false);

    private readonly service = inject(PrivacyServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    showClosed(closed: boolean): void {
        this.closed.set(closed);
        this.changePage(0);
    }

    create(): void {
        this.dialogs.open(DataRequestDialogComponent, {}, () => this.reload());
    }

    answer(request: PersonalDataRequestDto): void {
        this.dialogs.open(DataRequestDialogComponent, { request }, () => {}).onHidden.subscribe(() => this.reload());
    }

    protected fetch(max: number, skip: number): Observable<PersonalDataRequestDtoPagedResultDto> {
        return this.service.getRequests(this.closed(), max, skip);
    }
}
