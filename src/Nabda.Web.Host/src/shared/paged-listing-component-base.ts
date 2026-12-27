import { AppComponentBase } from 'shared/app-component-base';
import { ChangeDetectorRef, Component, DestroyRef, Injector, OnInit, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, ParamMap, Router } from '@angular/router';
import { LazyLoadEvent } from 'primeng/api';
import { PaginatorState } from 'primeng/paginator';
import { Table } from 'primeng/table';
import { EMPTY, Observable, Subject, defer } from 'rxjs';
import { catchError, distinctUntilChanged, finalize, map, switchMap } from 'rxjs/operators';

export class EntityDto {
    id: number;
}

export interface PagedResult<TEntityDto> {
    items?: TEntityDto[];
    totalCount?: number;
}

@Component({
    template: '',
})
export abstract class PagedListingComponentBase<TEntityDto> extends AppComponentBase implements OnInit {
    /** Filled from the URL only, so a reload, a shared link and the menu link all behave the same */
    readonly filters = signal<Record<string, string>>({});
    readonly hasFilters = computed(() => Object.keys(this.filters()).length > 0);
    readonly first = signal(0);
    readonly loadFailed = signal(false);
    rows = this.primengTableHelper.defaultRecordsCountPerPage;
    /** The filters this table reads from the URL. Patient data must never be one of them */
    protected readonly filterKeys: string[] = ['keyword', 'active'];
    protected cd: ChangeDetectorRef;

    private readonly _router = inject(Router);
    private readonly _route = inject(ActivatedRoute);
    private readonly _destroyRef = inject(DestroyRef);
    private readonly _reload = new Subject<void>();
    private _path: string;

    protected abstract dataTable: Table;

    constructor(injector: Injector, cd: ChangeDetectorRef) {
        super(injector);
        this.cd = cd;
    }

    /** undefined, never null: the service proxies throw on null */
    protected get activeFilter(): boolean | undefined {
        const active = this.filters()['active'];
        return active === undefined ? undefined : active === 'true';
    }

    ngOnInit(): void {
        this._reload
            .pipe(
                // switchMap drops the older request, so a slow answer never replaces newer rows
                switchMap(() =>
                    defer(() => {
                        this.loadFailed.set(false);
                        this.primengTableHelper.showLoadingIndicator();
                        return this.fetch(this.primengTableHelper.getSorting(this.dataTable), this.first(), this.rows);
                    }).pipe(
                        // Outside defer, so a throw from fetch itself ends neither the stream nor the loader
                        catchError(() => {
                            // The interceptor has already told the user
                            this.loadFailed.set(true);
                            return EMPTY;
                        }),
                        finalize(() => this.primengTableHelper.hideLoadingIndicator())
                    )
                ),
                takeUntilDestroyed(this._destroyRef)
            )
            .subscribe((result) => {
                // The page emptied, usually by deleting its last row: go back to one that has rows
                if (!result.items?.length && this.first() > 0) {
                    const lastPage = Math.max(0, Math.ceil(result.totalCount / this.rows) - 1);
                    this.first.set(Math.max(0, Math.min(lastPage * this.rows, this.first() - this.rows)));
                    this._reload.next();
                    return;
                }

                this.primengTableHelper.records = result.items;
                this.primengTableHelper.totalRecordsCount = result.totalCount;
                this.cd.markForCheck();
            });

        this._path = this.pathOf(this._router.url);
        this._route.queryParamMap
            .pipe(
                map((params) => this.readFilters(params)),
                distinctUntilChanged((a, b) => JSON.stringify(a) === JSON.stringify(b)),
                takeUntilDestroyed(this._destroyRef)
            )
            .subscribe((filters) => {
                this.filters.set(filters);
                this.first.set(0);
                this._reload.next();
            });
    }

    /** Loads the current page again */
    refresh(): void {
        this._reload.next();
    }

    /** The table was sorted */
    list(_event?: LazyLoadEvent): void {
        this._reload.next();
    }

    changePage(event: PaginatorState): void {
        this.first.set(event.first);
        this.rows = event.rows;
        this._reload.next();
    }

    setFilter(patch: Record<string, string>): void {
        // A search still waiting when the user leaves must not cancel the way out
        const leaving = this._router.currentNavigation();
        if (leaving && this.pathOf(this._router.serializeUrl(leaving.extractedUrl)) !== this._path) {
            return;
        }

        const queryParams: Record<string, string | null> = {};
        for (const [key, value] of Object.entries(patch)) {
            if (this.filterKeys.includes(key)) {
                queryParams[key] = value || null;
            }
        }
        if ('keyword' in patch) {
            queryParams['filterText'] = null;
        }

        this._router.navigate([], {
            relativeTo: this._route,
            queryParams,
            queryParamsHandling: 'merge',
            replaceUrl: true,
        });
    }

    clearFilters(): void {
        this.setFilter(Object.fromEntries(this.filterKeys.map((key) => [key, ''])));
    }

    /** A table with its own filters overrides this. null drops the value */
    protected sanitise(key: string, value: string): string | null {
        if (key === 'keyword') {
            return value.slice(0, 256);
        }
        if (key === 'active') {
            return value === 'true' || value === 'false' ? value : null;
        }
        return value;
    }

    private pathOf(url: string): string {
        return url.split(/[?#;(]/)[0];
    }

    /** Anyone can type in the address bar, so only values the server accepts get through */
    private readFilters(params: ParamMap): Record<string, string> {
        const filters: Record<string, string> = {};
        for (const key of this.filterKeys) {
            // filterText is the old name of keyword
            let value = params.get(key) ?? (key === 'keyword' ? params.get('filterText') : null);
            value = value && this.sanitise(key, value);
            if (value) {
                filters[key] = value;
            }
        }
        return filters;
    }

    protected abstract fetch(sorting: string, skip: number, max: number): Observable<PagedResult<TEntityDto>>;
    protected abstract delete(entity: TEntityDto): void;
}
