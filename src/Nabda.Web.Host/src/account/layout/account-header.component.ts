import { Component, ChangeDetectionStrategy } from '@angular/core';

import { LocalizePipe } from '@shared/pipes/localize.pipe';

@Component({
    selector: 'account-header',
    templateUrl: './account-header.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class AccountHeaderComponent {}
