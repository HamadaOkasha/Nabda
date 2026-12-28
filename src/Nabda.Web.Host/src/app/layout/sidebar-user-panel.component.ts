import { Component, ChangeDetectionStrategy, Injector, OnInit } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';

@Component({
    selector: 'sidebar-user-panel',
    templateUrl: './sidebar-user-panel.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
})
export class SidebarUserPanelComponent extends AppComponentBase implements OnInit {
    name = '';

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit() {
        this.name = this.appSession.getShownName();
    }
}
