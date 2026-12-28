import { ChangeDetectionStrategy, Component, computed, inject, Injector, OnInit } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AppComponentBase } from '@shared/app-component-base';
import { NoticesService } from '@shared/notices.service';

/** The way to the notifications, with how many are new. */
@Component({
    selector: 'header-notices',
    templateUrl: './header-notices.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [RouterLink],
})
export class HeaderNoticesComponent extends AppComponentBase implements OnInit {
    readonly unread = inject(NoticesService).unread;
    readonly shown = computed(() =>
        this.unread() < NoticesService.maxCounted ? `${this.unread()}` : `${NoticesService.maxCounted - 1}+`
    );
    readonly label = computed(() =>
        this.unread() ? this.l('NotificationsUnread', this.shown()) : this.l('Notifications')
    );

    private readonly notices = inject(NoticesService);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.notices.refresh();
    }
}
