import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { Gender, ProcedureRequirementDto } from '@shared/service-proxies/service-proxies';

/** What a procedure asks of the patient, for the staff to read. */
@Component({
    selector: 'app-procedure-requirements',
    templateUrl: './procedure-requirements.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
    styles: [
        `
            dd {
                white-space: pre-line;
            }
        `,
    ],
})
export class ProcedureRequirementsComponent {
    readonly requirements = input.required<ProcedureRequirementDto>();
    readonly Gender = Gender;
}
