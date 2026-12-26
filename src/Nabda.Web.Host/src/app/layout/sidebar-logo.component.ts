import { Component, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';

import { LocalizePipe } from '@shared/pipes/localize.pipe';

@Component({
    selector: 'sidebar-logo',
    templateUrl: './sidebar-logo.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [RouterLink, LocalizePipe],
})
export class SidebarLogoComponent {}
