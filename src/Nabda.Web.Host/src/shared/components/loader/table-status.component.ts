import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** Says a table is loading to screen readers. Stays in the page: text added to a new live region is often missed */
@Component({
    selector: 'app-table-status',
    template: `
        {{ loading() ? ('Loading' | localize) : '' }}
    `,
    host: { class: 'sr-only', role: 'status' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class TableStatusComponent {
    loading = input.required<boolean>();
}
