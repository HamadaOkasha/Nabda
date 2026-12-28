import { inject, Injectable, signal } from '@angular/core';
import { NoticeServiceProxy } from '@shared/service-proxies/service-proxies';

/** How many notifications the user has not read. The server says when there is a new one. */
@Injectable({ providedIn: 'root' })
export class NoticesService {
    /** The server counts no further. */
    static readonly maxCounted = 100;

    readonly unread = signal(0);

    /** Changes when a new one arrives. */
    readonly arrivals = signal(0);

    private readonly service = inject(NoticeServiceProxy);

    arrived(): void {
        this.arrivals.update((count) => count + 1);
        this.refresh();
    }

    /** Only a number beside the bell, so nothing is said if it cannot be loaded. */
    refresh(): void {
        this.service.getUnreadCount().subscribe({ next: (count) => this.unread.set(count), error: () => {} });
    }
}
