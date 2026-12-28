import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { addDays, isDay, today } from '@shared/helpers/dates';
import { PagedPage } from '@shared/paged-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AuditLogServiceProxy } from '@shared/service-proxies/service-proxies';

interface Row {
    id: number;
    time: { toDate(): Date };
    userName: string;
    isUserDeleted?: boolean;
    what: string;
    ipAddress?: string;
    failed?: boolean;
}

/** What the employees of Nabda did, and which documents they opened. */
@Component({
    templateUrl: './audit-log.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class AuditLogComponent extends PagedPage<Row> {
    readonly from = signal(addDays(today(), -6));
    readonly to = signal(today());
    readonly userName = signal('');
    readonly files = signal(false);

    private readonly service = inject(AuditLogServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    setPeriod(from: string, to: string): void {
        if (!isDay(from) || !isDay(to)) {
            return;
        }
        this.from.set(from);
        this.to.set(to);
        this.changePage(0);
    }

    setUser(name: string): void {
        this.userName.set(name.trim());
        this.changePage(0);
    }

    showFiles(files: boolean): void {
        this.files.set(files);
        this.changePage(0);
    }

    protected fetch(max: number, skip: number): Observable<{ items: Row[]; totalCount: number }> {
        const args = [this.from(), this.to(), this.userName() || undefined, max, skip] as const;
        return this.files()
            ? this.service.getFileAccess(...args).pipe(
                  map(({ items, totalCount }) => ({
                      totalCount,
                      items: items.map((i) => ({ ...i, what: `${i.action} ${i.entityType} ${i.entityId}` })),
                  }))
              )
            : this.service.getStaffActions(...args).pipe(
                  map(({ items, totalCount }) => ({
                      totalCount,
                      items: items.map((i) => ({ ...i, what: `${i.service} ${i.method}` })),
                  }))
              );
    }
}
