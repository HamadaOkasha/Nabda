import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { TableFilterComponent } from '@shared/components/table-filter/table-filter.component';
import { PagedPage } from '@shared/paged-page';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AccountStatus,
    ClinicActivationServiceProxy,
    ClinicDto,
    ClinicDtoPagedResultDto,
    ClinicStage,
    ReactivateDoctorInput,
    RejectDoctorInput,
    SuspendDoctorInput,
    VerificationStatus,
} from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { ApproveDialogComponent } from './approve-dialog.component';
import { PaymentDialogComponent } from './payment-dialog.component';
import { RefundDialogComponent } from './refund-dialog.component';
import { ReasonDialogComponent } from './reason-dialog.component';

/** Doctors whose page was accepted: payment, final approval, renewal, and stopping an account. */
@Component({
    templateUrl: './clinics.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [DayPipe, LocalizePipe, PageStateComponent, PaginatorModule, RouterLink, TableFilterComponent],
})
export class ClinicsComponent extends PagedPage<ClinicDto> {
    readonly AccountStatus = AccountStatus;
    readonly ClinicStage = ClinicStage;
    readonly VerificationStatus = VerificationStatus;
    readonly stages = [
        ClinicStage.WaitingForPayment,
        ClinicStage.WaitingForApproval,
        ClinicStage.Active,
        ClinicStage.Expired,
        ClinicStage.Rejected,
    ];
    readonly stageBadges = {
        [ClinicStage.WaitingForPayment]: 'badge-info',
        [ClinicStage.WaitingForApproval]: 'badge-info',
        [ClinicStage.Active]: 'badge-success',
        [ClinicStage.Expired]: 'badge-warning',
        [ClinicStage.Rejected]: 'badge-danger',
    };
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';
    readonly canPay = this.isGranted('Platform.Payments.Confirm');
    readonly canApprove = this.isGranted('Platform.Doctors.Approve');
    readonly canRefund = this.isGranted('Platform.Refunds');
    readonly canSuspend = this.isGranted('Platform.Tenants');
    readonly canHide = this.isGranted('Platform.Doctors.Hide');
    readonly canReview = this.isGranted('Platform.Doctors.ReviewLicense');

    // Not in the address, because what is typed is a name
    readonly keyword = signal('');
    readonly stage = signal<ClinicStage | null>(null);

    private readonly service = inject(ClinicActivationServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    search(keyword: string): void {
        if (keyword !== this.keyword()) {
            this.keyword.set(keyword);
            this.changePage(0);
        }
    }

    setStage(stage: ClinicStage | null): void {
        this.stage.set(stage);
        this.changePage(0);
    }

    clear(): void {
        this.keyword.set('');
        this.setStage(null);
    }

    pay(clinic: ClinicDto): void {
        this.dialogs
            .open(PaymentDialogComponent, { clinic }, () => {})
            // Loaded again when it failed too: another employee may have done it
            .onHidden.subscribe(() => this.reload());
    }

    approve(clinic: ClinicDto): void {
        this.dialogs.open(ApproveDialogComponent, { clinic }, () => {}).onHidden.subscribe(() => this.reload());
    }

    reject({ applicationId, applicationRowVersion, doctorName }: ClinicDto): void {
        const act = (reason: string) =>
            this.service.reject(new RejectDoctorInput({ applicationId, rowVersion: applicationRowVersion, reason }));
        const initialState = { heading: this.l('RejectFinallyOf', doctorName), hint: this.l('RejectFinallyHint'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    refund(clinic: ClinicDto): void {
        this.dialogs.open(RefundDialogComponent, { clinic }, () => {}).onHidden.subscribe(() => this.reload());
    }

    suspend({ doctorId, doctorName }: ClinicDto): void {
        const act = (reason: string) => this.service.suspend(new SuspendDoctorInput({ doctorId, reason }));
        const initialState = { heading: this.l('SuspendDoctor', doctorName), hint: this.l('SuspendHint'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    reactivate({ doctorId, doctorName }: ClinicDto): void {
        this.ask('ReactivateQuestion', doctorName, () =>
            this.run(this.service.reactivate(new ReactivateDoctorInput({ doctorId })))
        );
    }

    hide({ doctorId, doctorName }: ClinicDto): void {
        const act = (reason: string) => this.service.hide(new SuspendDoctorInput({ doctorId, reason }));
        const initialState = { heading: this.l('HidePageOf', doctorName), hint: this.l('HidePageHint'), act };
        this.dialogs.open(ReasonDialogComponent, initialState, () => {}).onHidden.subscribe(() => this.reload());
    }

    show({ doctorId }: ClinicDto): void {
        this.run(this.service.show(new ReactivateDoctorInput({ doctorId })));
    }

    protected fetch(max: number, skip: number): Observable<ClinicDtoPagedResultDto> {
        return this.service.getAll(this.stage() ?? undefined, this.keyword() || undefined, max, skip);
    }
}
