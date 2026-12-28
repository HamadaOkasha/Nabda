import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClinicActivationServiceProxy,
    ClosePageReportsInput,
    PageReportReason,
    PageReportServiceProxy,
    ReportedDoctorDto,
    ReportedDoctorDtoPagedResultDto,
    SuspendDoctorInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { ReasonDialogComponent } from './reason-dialog.component';

/** What visitors have reported about doctors' pages. */
@Component({
    templateUrl: './reports.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule],
})
export class ReportsComponent extends PagedPage<ReportedDoctorDto> {
    readonly PageReportReason = PageReportReason;

    private readonly service = inject(PageReportServiceProxy);
    private readonly clinics = inject(ClinicActivationServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    hide({ doctorId, doctorName }: ReportedDoctorDto): void {
        const act = (reason: string) => this.clinics.hide(new SuspendDoctorInput({ doctorId, reason }));
        const initialState = { heading: this.l('HidePageOf', doctorName), hint: this.l('HidePageHint'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    close({ doctorId, doctorName, lastReportId }: ReportedDoctorDto): void {
        this.ask('CloseReportsQuestion', doctorName, () =>
            this.run(this.service.close(new ClosePageReportsInput({ doctorId, lastReportId })))
        );
    }

    protected fetch(max: number, skip: number): Observable<ReportedDoctorDtoPagedResultDto> {
        return this.service.getAll(max, skip);
    }
}
