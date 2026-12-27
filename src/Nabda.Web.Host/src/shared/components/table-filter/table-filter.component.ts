import {
    ChangeDetectionStrategy,
    Component,
    OnChanges,
    OnDestroy,
    SimpleChanges,
    ElementRef,
    input,
    output,
    signal,
    viewChild,
} from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

let instances = 0;

/** The filters above a table. A table's own filters go inside the element */
@Component({
    selector: 'app-table-filter',
    templateUrl: './table-filter.component.html',
    host: { class: 'table-filter' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class TableFilterComponent implements OnChanges, OnDestroy {
    keyword = input('');
    /** '' for all, 'true' or 'false' */
    status = input('');
    showStatus = input(true);
    hasFilters = input(false);
    /** null until the first answer */
    total = input<number | null>(null);
    filterChange = output<Record<string, string>>();
    cleared = output<void>();

    readonly statusOptions = [
        { value: '', label: 'All' },
        { value: 'true', label: 'Active' },
        { value: 'false', label: 'Inactive' },
    ];
    readonly text = signal('');
    /** One radio group per table, or two tables would share a selection */
    readonly statusName = `table-filter-status-${++instances}`;
    private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');
    private sent = '';
    private timer: ReturnType<typeof setTimeout>;

    ngOnChanges(changes: SimpleChanges): void {
        // Our own search coming back from the URL must not overwrite what was typed since
        if (changes['keyword'] && this.keyword() !== this.sent) {
            this.reset(this.keyword());
        }
    }

    ngOnDestroy(): void {
        clearTimeout(this.timer);
    }

    type(value: string): void {
        this.text.set(value);
        clearTimeout(this.timer);
        this.timer = setTimeout(() => this.search(), 400);
    }

    search(): void {
        clearTimeout(this.timer);
        this.sent = this.text().trim();
        this.filterChange.emit({ keyword: this.sent });
    }

    clearSearch(): void {
        this.text.set('');
        this.search();
        this.box().nativeElement.focus();
    }

    /** Also used by the empty table's button, so a waiting search is dropped there too */
    clearAll(): void {
        this.reset('');
        this.cleared.emit();
        // The button is about to disappear
        this.box().nativeElement.focus();
    }

    private reset(value: string): void {
        clearTimeout(this.timer);
        this.sent = value;
        this.text.set(value);
    }
}
