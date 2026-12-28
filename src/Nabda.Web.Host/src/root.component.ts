import { Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import {
    NavigationCancel,
    NavigationEnd,
    NavigationError,
    NavigationStart,
    Router,
    RouterOutlet,
} from '@angular/router';

@Component({
    selector: 'app-root',
    template: `
        @if (navigating()) {
            <div class="route-progress" aria-hidden="true"></div>
        }
        <router-outlet></router-outlet>
    `,
    standalone: true,
    imports: [RouterOutlet],
})
export class RootComponent {
    readonly navigating = signal(false);

    constructor() {
        const router = inject(Router);
        // The splash (index.html) stays over the blank page while the first lazy route downloads
        const removeSplash = () => document.querySelector('.app-splash')?.remove();

        router.events.pipe(takeUntilDestroyed()).subscribe((event) => {
            if (event instanceof NavigationStart) {
                this.navigating.set(true);
            } else if (event instanceof NavigationEnd || event instanceof NavigationError) {
                this.navigating.set(false);
                removeSplash();
            } else if (event instanceof NavigationCancel) {
                this.navigating.set(false);
                // A guard that redirects cancels first; only give up if nothing follows
                setTimeout(() => {
                    if (!router.currentNavigation()) {
                        removeSplash();
                    }
                });
            }
        });
    }
}
