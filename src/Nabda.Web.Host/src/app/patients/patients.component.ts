import { ChangeDetectorRef, Component, inject, Injector, ViewChild } from '@angular/core';
import { RouterLink } from '@angular/router';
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
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { PrivateSearchListingBase } from '@shared/private-search-listing-base';
import { PatientDto, PatientDtoPagedResultDto, PatientServiceProxy } from '@shared/service-proxies/service-proxies';

@Component({
    templateUrl: './patients.component.html',
    animations: [appModuleAnimation()],
    standalone: true,
    imports: [
        LocalizePipe,
        PaginatorModule,
        PrimeTemplate,
        PulseLoaderComponent,
        RouterLink,
        SkeletonRowComponent,
        TableEmptyComponent,
        TableFilterComponent,
        TableModule,
        TableStatusComponent,
    ],
})
export class PatientsComponent extends PrivateSearchListingBase<PatientDto> {
    @ViewChild('dataTable', { static: true }) dataTable: Table;

    readonly canViewAppointments = this.isGranted('Clinic.Appointments.View');
    private readonly service = inject(PatientServiceProxy);

    constructor(injector: Injector, cd: ChangeDetectorRef) {
        super(injector, cd);
    }

    protected fetch(_sorting: string, skip: number, max: number): Observable<PatientDtoPagedResultDto> {
        return this.service.getAll(this.keyword() || undefined, max, skip);
    }
}
