import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    EmergencyAbsenceDto,
    EmergencyAbsenceDtoPagedResultDto,
    EmergencyAbsenceServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { AbsenceDialogComponent } from './absence-dialog.component';
import { ABSENCE_BADGES, absenceState } from './absence-state';

/** The times when the doctor suddenly could not be there. */
@Component({
    templateUrl: './absences.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule, RouterLink],
})
export class AbsencesComponent extends PagedPage<EmergencyAbsenceDto> {
    readonly stateOf = absenceState;
    readonly badges = ABSENCE_BADGES;

    private readonly service = inject(EmergencyAbsenceServiceProxy);
    private readonly dialogs = inject(SetupDialogs);
    private readonly router = inject(Router);

    constructor(injector: Injector) {
        super(injector);
    }

    /** Then shows whom it touches. */
    add(): void {
        const dialog = this.dialogs.open(AbsenceDialogComponent, {}, () =>
            this.router.navigate(['/app/absences', dialog.content.savedId])
        );
    }

    protected fetch(max: number, skip: number): Observable<EmergencyAbsenceDtoPagedResultDto> {
        return this.service.getAll(max, skip);
    }
}
