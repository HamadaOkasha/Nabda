import { EMPTY, Observable } from 'rxjs';
import { expand, reduce } from 'rxjs/operators';

const PAGE = 100;

/** Every row of a list that can be longer than the largest page the API gives. */
export function loadAll<T>(
    load: (max: number, skip: number) => Observable<{ items?: T[]; totalCount: number }>
): Observable<T[]> {
    let loaded = 0;
    return load(PAGE, 0).pipe(
        expand((page) => {
            loaded += page.items.length;
            return page.items.length && loaded < page.totalCount ? load(PAGE, loaded) : EMPTY;
        }),
        reduce((all, page) => [...all, ...page.items], [] as T[])
    );
}
