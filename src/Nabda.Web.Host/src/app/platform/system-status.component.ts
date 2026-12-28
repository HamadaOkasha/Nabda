import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    NotificationChannel,
    SystemStatusDto,
    SystemStatusServiceProxy,
} from '@shared/service-proxies/service-proxies';

const LATE_MINUTES = 10;

/** Whether messages and the other work in the background get done. */
@Component({
    templateUrl: './system-status.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent],
})
export class SystemStatusComponent extends LoadedPage<SystemStatusDto> {
    readonly NotificationChannel = NotificationChannel;
    /** By the clock of the server */
    readonly isLate = computed(() => {
        const status = this.data();
        return !!status?.waitingSince && status.time.diff(status.waitingSince, 'minutes') >= LATE_MINUTES;
    });

    private readonly service = inject(SystemStatusServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    retry(): void {
        this.ask('RetryFailedQuestion', `${this.data().retryableWork}`, () => this.run(this.service.retryFailed()));
    }

    protected load(): Observable<SystemStatusDto> {
        return this.service.get();
    }
}
