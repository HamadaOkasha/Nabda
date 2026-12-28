import { Directive, inject, Injector, signal } from '@angular/core';
import { Observable } from 'rxjs';
import { PagedPage } from '@shared/paged-page';
import { EntityDto } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';

interface Named {
    id: number;
    nameAr?: string;
    nameEn?: string;
    isActive: boolean;
}

interface NamedService {
    activate(input: EntityDto): Observable<void>;
    deactivate(input: EntityDto): Observable<void>;
    delete(id: number): Observable<void>;
}

/** What the lists of specialties and of areas have in common. */
@Directive()
export abstract class NamedList<T extends Named> extends PagedPage<T> {
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly keyword = signal('');
    /** '' for all, 'true' or 'false' */
    readonly status = signal('');

    protected readonly dialogs = inject(SetupDialogs);
    protected abstract readonly service: NamedService;

    constructor(injector: Injector) {
        super(injector);
    }

    protected get isActive(): boolean | undefined {
        return this.status() ? this.status() === 'true' : undefined;
    }

    nameOf(item: Named): string {
        return this.isArabic ? item.nameAr : item.nameEn;
    }

    setFilter({ keyword, active }: Record<string, string>): void {
        this.keyword.update((old) => keyword ?? old);
        this.status.update((old) => active ?? old);
        this.changePage(0);
    }

    clearFilters(): void {
        this.setFilter({ keyword: '', active: '' });
    }

    setActive({ id }: Named, isActive: boolean): void {
        const input = new EntityDto({ id });
        this.run(isActive ? this.service.activate(input) : this.service.deactivate(input));
    }

    remove(item: Named): void {
        this.ask('DeleteQuestion', this.nameOf(item), () =>
            this.run(this.service.delete(item.id), 'SuccessfullyDeleted')
        );
    }
}
