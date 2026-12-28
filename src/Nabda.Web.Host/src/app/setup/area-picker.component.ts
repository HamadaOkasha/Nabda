import { ChangeDetectionStrategy, Component, DestroyRef, ElementRef, forwardRef, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { EMPTY, forkJoin, noop, Observable, of, Subject } from 'rxjs';
import { catchError, map, switchMap } from 'rxjs/operators';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { GeoLevel, GeoUnitServiceProxy, PublicGeoUnitDto } from '@shared/service-proxies/service-proxies';

interface Step {
    options: PublicGeoUnitDto[];
    id?: number;
}

let nextId = 0;

/** Narrows down from the governorate. The value is the last choice, once it is a markaz or smaller. */
@Component({
    selector: 'app-area-picker',
    template: `
        @if (failed()) {
            <p role="alert">{{ 'LoadFailed' | localize }}</p>
            <button type="button" class="btn btn-default" (click)="restart()">{{ 'Retry' | localize }}</button>
        }
        <div class="form-row">
            @for (step of steps(); track $index) {
                <!-- One country is no choice -->
                @if ($index > 0 || step.options.length > 1) {
                    <div class="col-sm-6 mb-2">
                        <label [for]="idPrefix + $index">{{ 'AreaLevel_' + levelOf(step) | localize }}</label>
                        <select
                            class="custom-select"
                            [id]="idPrefix + $index"
                            [disabled]="disabled()"
                            (change)="choose($index, +$any($event.target).value || undefined)"
                            (blur)="touched()">
                            <option value="" [selected]="!step.id">{{ 'Choose' | localize }}</option>
                            @for (option of step.options; track option.id) {
                                <option [value]="option.id" [selected]="option.id === step.id">
                                    {{ isArabic ? option.nameAr : option.nameEn || option.nameAr }}
                                </option>
                            }
                        </select>
                    </div>
                }
            }
        </div>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
    providers: [{ provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => AreaPickerComponent), multi: true }],
})
export class AreaPickerComponent implements ControlValueAccessor {
    readonly el = inject<ElementRef<HTMLElement>>(ElementRef);
    readonly steps = signal<Step[]>([]);
    readonly failed = signal(false);
    readonly disabled = signal(false);
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly idPrefix = `area-${nextId++}-`;

    touched: () => void = noop;
    private changed: (value: number | null) => void = noop;
    private value: number | undefined;
    private readonly work = new Subject<Observable<Step[]>>();
    private readonly service = inject(GeoUnitServiceProxy);

    constructor() {
        this.work
            .pipe(
                // A newer choice replaces one that is still loading
                switchMap((steps) => {
                    this.failed.set(false);
                    return steps.pipe(
                        catchError(() => {
                            this.failed.set(true);
                            return EMPTY;
                        })
                    );
                }),
                takeUntilDestroyed(inject(DestroyRef))
            )
            .subscribe((steps) => this.steps.set(steps));
    }

    writeValue(id: number | null | undefined): void {
        this.value = id ?? undefined;
        this.restart();
    }

    registerOnChange(changed: (value: number | null) => void): void {
        this.changed = changed;
    }

    registerOnTouched(touched: () => void): void {
        this.touched = touched;
    }

    setDisabledState(isDisabled: boolean): void {
        this.disabled.set(isDisabled);
    }

    choose(index: number, id: number | undefined): void {
        const steps = [...this.steps().slice(0, index), { ...this.steps()[index], id }];
        this.steps.set(steps);
        const last = steps
            .map((step) => step.options.find((option) => option.id === step.id))
            .filter((unit) => unit && unit.level >= GeoLevel.Markaz)
            .pop();
        this.value = last?.id;
        this.changed(this.value ?? null);
        this.work.next(this.withNext(steps));
    }

    restart(): void {
        const path = this.value
            ? this.service.getActivePath(this.value).pipe(map((result) => result.items.map((unit) => unit.id)))
            : of([]);

        this.work.next(
            path.pipe(
                switchMap((ids) =>
                    ids.length
                        ? forkJoin([undefined, ...ids].map((id) => this.children(id))).pipe(
                              map((lists) =>
                                  lists
                                      .map((options, i) => ({ options, id: ids[i] }))
                                      .filter((step) => step.options.length)
                              )
                          )
                        : this.withNext([])
                )
            )
        );
    }

    levelOf(step: Step): GeoLevel {
        // Cities and villages are listed together
        return step.options[0].level === GeoLevel.City ? GeoLevel.Village : step.options[0].level;
    }

    /** Adds the list below the last choice. The only country is chosen for the user. */
    private withNext(steps: Step[]): Observable<Step[]> {
        const parent = steps[steps.length - 1];
        if (parent && !parent.id) {
            return of(steps);
        }

        return this.children(parent?.id).pipe(
            switchMap((options) => {
                if (!options.length) {
                    return of(steps);
                }
                return !parent && options.length === 1
                    ? this.withNext([{ options, id: options[0].id }])
                    : of([...steps, { options }]);
            })
        );
    }

    private children(parentId: number | undefined): Observable<PublicGeoUnitDto[]> {
        return this.service.getActiveChildren(parentId).pipe(map((result) => result.items));
    }
}
