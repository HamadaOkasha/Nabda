import { ChangeDetectionStrategy, Component, inject, Injector, OnInit } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AppComponentBase } from '@shared/app-component-base';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppMenu } from '../layout/app-menu';

/** The way to every page the user can open. A doctor without a clinic yet goes on with their application. */
@Component({
    templateUrl: './home.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, RouterLink],
})
export class HomeComponent extends AppComponentBase implements OnInit {
    readonly links = inject(AppMenu)
        .getLinks()
        .filter((link) => link.route !== '/app/home');
    private readonly router = inject(Router);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.appSession.isApplicant) {
            this.router.navigate(['/app/application'], { replaceUrl: true });
        }
    }
}
