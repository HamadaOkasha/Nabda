import { ChangeDetectorRef, Component, computed, inject, Injector, signal, ViewChild } from '@angular/core';
import { PrimeTemplate } from 'primeng/api';
import { PaginatorModule } from 'primeng/paginator';
import { Table, TableModule } from 'primeng/table';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { SkeletonRowComponent } from '@shared/components/loader/skeleton-row.component';
import { TableStatusComponent } from '@shared/components/loader/table-status.component';
import { TableEmptyComponent } from '@shared/components/table-filter/table-empty.component';
import { TableFilterComponent } from '@shared/components/table-filter/table-filter.component';
import { addDays, daysBetween, isDay, today } from '@shared/helpers/dates';
import { ClockPipe, DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PrivateSearchListingBase } from '@shared/private-search-listing-base';
import {
    AppointmentDto,
    AppointmentPaymentStatus,
    AppointmentDtoPagedResultDto,
    AppointmentServiceProxy,
    AppointmentStatus,
    AppointmentType,
    BranchDto,
    BranchServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { AppointmentDialogs } from './appointment-dialogs.service';
import { PAYMENT_BADGES } from '../payments/payment-status';
import { STATUS_BADGES } from './appointment-status';

/** The last day may be this many days after the first one. */
const MAX_DAYS = 92;
const DEFAULT_DAYS = 6;

@Component({
    templateUrl: './appointments.component.html',
    animations: [appModuleAnimation()],
    standalone: true,
    imports: [
        ClockPipe,
        DayPipe,
        LocalizePipe,
        PaginatorModule,
        PrimeTemplate,
        PulseLoaderComponent,
        SkeletonRowComponent,
        TableEmptyComponent,
        TableFilterComponent,
        TableModule,
        TableStatusComponent,
    ],
})
export class AppointmentsComponent extends PrivateSearchListingBase<AppointmentDto> {
    @ViewChild('dataTable', { static: true }) dataTable: Table;

    readonly branches = signal<BranchDto[]>([]);
    /** All appointments of one patient, whatever their dates. */
    readonly patientId = computed(() => Number(this.filters()['patient']) || undefined);
    readonly from = computed(() => this.filters()['from'] ?? today());
    readonly to = computed(() => {
        const to = this.filters()['to'] ?? addDays(this.from(), DEFAULT_DAYS);
        const length = daysBetween(this.from(), to);
        return length < 0 ? this.from() : length > MAX_DAYS ? addDays(this.from(), MAX_DAYS) : to;
    });

    readonly statuses = Object.values(AppointmentStatus).filter((value) => typeof value === 'number');
    readonly badges = STATUS_BADGES;
    readonly paymentBadges = PAYMENT_BADGES;
    readonly AppointmentPaymentStatus = AppointmentPaymentStatus;
    readonly AppointmentStatus = AppointmentStatus;
    readonly AppointmentType = AppointmentType;
    readonly canCreate = this.isGranted('Clinic.Appointments.Create');
    protected override readonly filterKeys = ['from', 'to', 'branch', 'status', 'patient'];

    private readonly service = inject(AppointmentServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);
    private readonly dialogs = inject(AppointmentDialogs);

    constructor(injector: Injector, cd: ChangeDetectorRef) {
        super(injector, cd);
    }

    override ngOnInit(): void {
        super.ngOnInit();
        this.branchService.getAll(100, 0).subscribe((result) => this.branches.set(result.items));
    }

    create(): void {
        this.dialogs.create(null, () => this.refresh());
    }

    show(appointment: AppointmentDto): void {
        this.dialogs.details(appointment.id, () => this.refresh());
    }

    protected override sanitise(key: string, value: string): string | null {
        const isValid =
            key === 'from' || key === 'to'
                ? isDay(value)
                : key === 'status'
                  ? /^[0-6]$/.test(value)
                  : /^[1-9]\d{0,8}$/.test(value);
        return isValid ? value : null;
    }

    protected fetch(_sorting: string, skip: number, max: number): Observable<AppointmentDtoPagedResultDto> {
        const patientId = this.patientId();
        const status = this.filters()['status'];
        return this.service.getAll(
            patientId ? undefined : this.from(),
            patientId ? undefined : this.to(),
            Number(this.filters()['branch']) || undefined,
            status === undefined ? undefined : Number(status),
            patientId,
            this.keyword() || undefined,
            max,
            skip
        );
    }
}
