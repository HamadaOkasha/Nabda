import { ChangeDetectionStrategy, Component } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** The logo line, running. Styled in design.less */
@Component({
    selector: 'app-pulse-loader',
    template: `
        <svg viewBox="0 0 64 50" aria-hidden="true">
            <path class="pulse-track" pathLength="100" d="M4 35H15L21 7L42 43L47 15H60" />
            <path class="pulse-line" pathLength="100" d="M4 35H15L21 7L42 43L47 15H60" />
        </svg>
        <span>{{ 'Loading' | localize }}</span>
    `,
    host: { class: 'pulse-loader', role: 'status' },
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class PulseLoaderComponent {}
