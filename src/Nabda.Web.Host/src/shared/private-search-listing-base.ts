import { ChangeDetectorRef, Component, computed, Injector, signal } from '@angular/core';
import { PagedListingComponentBase } from './paged-listing-component-base';

/** A table of patients: what is typed into its search is a name or a phone number, so it stays out of the address bar. */
@Component({ template: '' })
export abstract class PrivateSearchListingBase<TEntityDto> extends PagedListingComponentBase<TEntityDto> {
    readonly keyword = signal('');
    readonly isFiltered = computed(() => this.hasFilters() || !!this.keyword());
    protected override readonly filterKeys: string[] = [];

    constructor(injector: Injector, cd: ChangeDetectorRef) {
        super(injector, cd);
    }

    override setFilter(patch: Record<string, string>): void {
        const { keyword, ...rest } = patch;
        if (Object.keys(rest).length) {
            super.setFilter(rest);
        }
        if (keyword !== undefined && keyword !== this.keyword()) {
            this.keyword.set(keyword);
            this.first.set(0);
            this.refresh();
        }
    }

    override clearFilters(): void {
        this.setFilter({ keyword: '', ...Object.fromEntries(this.filterKeys.map((key) => [key, ''])) });
    }
}
