import { DestroyRef, Directive, inject, Injector, OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { EMPTY, Observable, Subject } from 'rxjs';
import { catchError, finalize, switchMap, tap } from 'rxjs/operators';
import { AppComponentBase } from '@shared/app-component-base';

/** A page that loads all it shows at once, and loads it again after each change. */
@Directive()
export abstract class LoadedPage<T> extends AppComponentBase implements OnInit {
    readonly data = signal<T | null>(null);
    readonly failed = signal(false);
    readonly busy = signal(false);

    private readonly requests = new Subject<void>();
    private readonly destroyed = inject(DestroyRef);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.requests
            .pipe(
                switchMap(() => {
                    this.failed.set(false);
                    return this.load().pipe(
                        catchError(() => {
                            this.failed.set(true);
                            return EMPTY;
                        })
                    );
                }),
                takeUntilDestroyed(this.destroyed)
            )
            .subscribe((data) => this.data.set(data));
        this.reload();
    }

    reload(): void {
        this.requests.next();
    }

    /** One change at a time. A failed one may have changed something too, so the page loads either way. */
    protected run<R>(action: Observable<R>, message: string | ((result: R) => void) = 'SavedSuccessfully'): void {
        if (this.busy()) {
            return;
        }
        this.busy.set(true);
        action
            .pipe(
                finalize(() => {
                    this.busy.set(false);
                    this.reload();
                }),
                takeUntilDestroyed(this.destroyed)
            )
            .subscribe({
                next: (result) =>
                    typeof message === 'string' ? this.notify.success(this.l(message)) : message(result),
                // The HTTP layer has already told the user
                error: () => {},
            });
    }

    /**
     * Unlike a change of the list, what was typed stays when it could not be saved. Busy until the page has loaded again,
     * because that replaces what is in the form.
     */
    protected saveForm(action: Observable<unknown>): void {
        this.busy.set(true);
        action
            .pipe(
                tap(() => this.notify.success(this.l('SavedSuccessfully'))),
                switchMap(() =>
                    this.load().pipe(
                        catchError(() => {
                            this.failed.set(true);
                            return EMPTY;
                        })
                    )
                ),
                finalize(() => this.busy.set(false)),
                takeUntilDestroyed(this.destroyed)
            )
            .subscribe({
                next: (data) => this.data.set(data),
                error: () => {},
            });
    }

    protected ask(question: string, argument: string, yes: () => void): void {
        this.message.confirm(this.l(question, argument), undefined, (isSure: boolean) => {
            if (isSure) {
                yes();
            }
        });
    }

    protected abstract load(): Observable<T>;
}
