import { ChangeDetectionStrategy, Component, input } from '@angular/core';

/** A placeholder shaped like a table row: the data cells, then the actions cell */
@Component({
    selector: 'tr[appSkeletonRow]',
    template: `
        @for (column of columns(); track $index) {
            <td role="cell" [attr.data-label]="column">
                <span class="skeleton" [class.skeleton-narrow]="narrow().includes($index)">&nbsp;</span>
            </td>
        }
        @if (actions().length) {
            <td role="cell" class="row-actions">
                <!-- The real labels, unseen, so the buttons take the same room as the real ones -->
                @for (action of actions(); track $index) {
                    <span class="btn btn-sm skeleton">
                        <i class="fas fa-square"></i>
                        <span class="btn-text">{{ action }}</span>
                    </span>
                }
            </td>
        }
    `,
    host: { class: 'skeleton-row', 'aria-hidden': 'true' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
})
export class SkeletonRowComponent {
    columns = input.required<string[]>();
    actions = input<string[]>([]);
    /** Indexes of columns holding a short value, such as a badge */
    narrow = input<number[]>([]);
}
