import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PulseLoaderComponent } from '../loader/pulse-loader.component';

/** What a page shows while its data loads, and when it could not be loaded. */
@Component({
    selector: 'app-page-state',
    template: `
        @if (failed()) {
            <div class="alert alert-warning" role="alert">
                {{ 'LoadFailed' | localize }}
                <button type="button" class="btn btn-default" (click)="retry.emit()">{{ 'Retry' | localize }}</button>
            </div>
        } @else if (!loaded()) {
            <div class="text-center p-4"><app-pulse-loader></app-pulse-loader></div>
        }
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PulseLoaderComponent],
})
export class PageStateComponent {
    readonly loaded = input.required<boolean>();
    readonly failed = input.required<boolean>();
    readonly retry = output<void>();
}
