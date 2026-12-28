import { computed, signal } from '@angular/core';
import { Table } from 'primeng/table';

export class PrimengTableHelper {
    predefinedRecordsCountPerPage = [5, 10, 25, 50, 100];

    defaultRecordsCountPerPage = 10;

    resizableColumns: false;

    totalRecordsCount = 0;

    records: any[];

    readonly isLoading = computed(() => this.pendingRequests() > 0);
    private readonly pendingRequests = signal(0);

    /** Placeholder rows for a load with nothing to show yet */
    skeletonRows(pageSize = this.defaultRecordsCountPerPage): number[] {
        return this.records?.length ? [] : Array.from({ length: Math.min(pageSize, 10) }, (_, i) => i);
    }

    showLoadingIndicator(): void {
        this.pendingRequests.update((count) => count + 1);
    }

    hideLoadingIndicator(): void {
        this.pendingRequests.update((count) => Math.max(0, count - 1));
    }

    getSorting(table: Table): string {
        let sorting = '';

        if (table.sortMode === 'multiple') {
            if (table.multiSortMeta) {
                for (let i = 0; i < table.multiSortMeta.length; i++) {
                    const element = table.multiSortMeta[i];
                    if (i > 0) {
                        sorting += ',';
                    }
                    sorting += element.field;
                    if (element.order === 1) {
                        sorting += ' ASC';
                    } else if (element.order === -1) {
                        sorting += ' DESC';
                    }
                }
            }
        } else {
            if (table.sortField) {
                sorting = table.sortField;
                if (table.sortOrder === 1) {
                    sorting += ' ASC';
                } else if (table.sortOrder === -1) {
                    sorting += ' DESC';
                }
            }
        }

        return sorting;
    }
}
