import { Directive, Injector, signal } from '@angular/core';
import { Observable, of } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { LoadedPage } from '@shared/loaded-page';

interface Rows<T> {
    items?: T[];
    totalCount: number;
}

/** A page with a list that is loaded in parts. */
@Directive()
export abstract class PagedPage<T> extends LoadedPage<Rows<T>> {
    readonly rows = 20;
    readonly first = signal(0);

    constructor(injector: Injector) {
        super(injector);
    }

    changePage(first: number): void {
        this.first.set(first);
        this.reload();
    }

    protected load(): Observable<Rows<T>> {
        return this.fetch(this.rows, this.first()).pipe(
            switchMap((page) => {
                if (page.items.length || !this.first()) {
                    return of(page);
                }
                // The last row of the last part is gone
                this.first.set(0);
                return this.fetch(this.rows, 0);
            })
        );
    }

    protected abstract fetch(max: number, skip: number): Observable<Rows<T>>;
}
