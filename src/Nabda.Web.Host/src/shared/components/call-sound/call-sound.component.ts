import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { PatientCaller } from '@shared/helpers/patient-caller';
import { LocalizePipe } from '@shared/pipes/localize.pipe';

/** Whether this browser calls patients aloud, and the button that changes it. */
@Component({
    selector: 'app-call-sound',
    template: `
        <button type="button" class="btn btn-default" (click)="caller.toggle()">
            <i class="fas" [class]="isOn() ? 'fa-volume-up' : 'fa-volume-mute'" aria-hidden="true"></i>
            {{ (isOn() ? 'CallSoundOn' : caller.muted() ? 'CallSoundOff' : 'CallSoundBlocked') | localize }}
        </button>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class CallSoundComponent {
    readonly caller = inject(PatientCaller);
    readonly isOn = this.caller.isOn;
}
