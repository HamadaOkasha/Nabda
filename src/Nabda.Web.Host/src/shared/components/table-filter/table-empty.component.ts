import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** Says why a table has no rows, and offers a way out when the filters are the reason */
@Component({
    selector: 'app-table-empty',
    template: `
        @if (failed()) {
            <p role="alert">{{ 'LoadFailed' | localize }}</p>
            <button type="button" class="btn btn-default retry" (click)="retry.emit()">
                {{ 'Retry' | localize }}
            </button>
        } @else if (filtered()) {
            <p>{{ 'NoMatches' | localize }}</p>
            <button type="button" class="btn btn-default clear-filters" (click)="cleared.emit()">
                {{ 'ClearAll' | localize }}
            </button>
        } @else {
            {{ 'NoData' | localize }}
        }
    `,
    host: { '[class.primeng-no-data]': '!failed()', '[class.primeng-load-failed]': 'failed()' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class TableEmptyComponent {
    filtered = input.required<boolean>();
    cleared = output<void>();
    failed = input(false);
    retry = output<void>();
}
