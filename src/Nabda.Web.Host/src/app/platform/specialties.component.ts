import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { TableFilterComponent } from '@shared/components/table-filter/table-filter.component';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    CreateSpecialtyDto,
    SpecialtyDto,
    SpecialtyDtoPagedResultDto,
    SpecialtyServiceProxy,
    UpdateSpecialtyDto,
} from '@shared/service-proxies/service-proxies';
import { NameDialogComponent, NameInput } from './name-dialog.component';
import { NamedList } from './named-list';

@Component({
    templateUrl: './specialties.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent, PaginatorModule, TableFilterComponent],
})
export class SpecialtiesComponent extends NamedList<SpecialtyDto> {
    protected readonly service = inject(SpecialtyServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(specialty?: SpecialtyDto): void {
        const input: NameInput = {
            nameAr: specialty?.nameAr ?? '',
            nameEn: specialty?.nameEn ?? '',
            sortOrder: specialty?.sortOrder ?? 0,
        };
        const act = ({ nameAr, nameEn, sortOrder }: NameInput) =>
            specialty
                ? this.service.update(new UpdateSpecialtyDto({ id: specialty.id, nameAr, nameEn, sortOrder }))
                : this.service.create(new CreateSpecialtyDto({ nameAr, nameEn, sortOrder }));
        const heading = specialty ? this.l('EditSpecialty') : this.l('NewSpecialty');
        this.dialogs.open(NameDialogComponent, { heading, hasOrder: true, input, act }, () => this.reload());
    }

    protected fetch(max: number, skip: number): Observable<SpecialtyDtoPagedResultDto> {
        return this.service.getAll(max, this.keyword() || undefined, this.isActive, skip);
    }
}
