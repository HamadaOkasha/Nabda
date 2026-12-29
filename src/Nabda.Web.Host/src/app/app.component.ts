import { Component, Injector, OnDestroy, OnInit, Renderer2 } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { SignalRAspNetCoreHelper } from '@shared/helpers/SignalRAspNetCoreHelper';
import { AuthSessionService } from '@shared/auth/auth-session.service';
import { LayoutStoreService } from '@shared/layout/layout-store.service';
import { NoticesService } from '@shared/notices.service';
import { OfflineKeeper } from '@shared/offline/offline-keeper';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { HeaderComponent } from './layout/header.component';
import { SidebarComponent } from './layout/sidebar.component';
import { RouterOutlet } from '@angular/router';
import { FooterComponent } from './layout/footer.component';

@Component({
    templateUrl: './app.component.html',
    standalone: true,
    imports: [HeaderComponent, SidebarComponent, RouterOutlet, FooterComponent, LocalizePipe],
})
export class AppComponent extends AppComponentBase implements OnInit, OnDestroy {
    sidebarExpanded: boolean;
    private onNotice: () => void;

    constructor(
        injector: Injector,
        private renderer: Renderer2,
        private _layoutStore: LayoutStoreService,
        private _session: AuthSessionService,
        private _notices: NoticesService,
        readonly offline: OfflineKeeper
    ) {
        super(injector);
    }

    ngOnInit(): void {
        this.renderer.addClass(document.body, 'sidebar-mini');
        // The sidebar is as tall as the screen, not the page, so it looks the same on every page and stays in view
        this.renderer.addClass(document.body, 'layout-fixed');

        SignalRAspNetCoreHelper.initSignalR(this._session);
        if (this.appSession.tenantId) {
            void this.offline.start(this.appSession.userId);
        }

        this.onNotice = () => this.showNotice();
        abp.event.on('abp.notifications.received', this.onNotice);

        this._layoutStore.sidebarExpanded.subscribe((value) => {
            this.sidebarExpanded = value;
        });
    }

    ngOnDestroy(): void {
        abp.event.off('abp.notifications.received', this.onNotice);
    }

    toggleSidebar(): void {
        this._layoutStore.setSidebarExpanded(!this.sidebarExpanded);
    }

    /** Only says that there is one. Its text is on the page, where others do not see it by chance. */
    private showNotice(): void {
        this._notices.arrived();
        const text = this.l('NewNotification');
        this.notify.info(text);
        // Refused by the user or the browser: the message above is enough
        Push.create(this.l('AppName'), {
            body: text,
            timeout: 6000,
            onClick: function () {
                window.focus();
                this.close();
            },
        }).catch(() => {});
    }
}
