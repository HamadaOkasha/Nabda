import { ChangeDetectionStrategy, Component, inject, Injector, signal } from '@angular/core';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { TableFilterComponent } from '@shared/components/table-filter/table-filter.component';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    CreateGeoUnitDto,
    GeoLevel,
    GeoUnitDto,
    GeoUnitDtoPagedResultDto,
    GeoUnitServiceProxy,
    UpdateGeoUnitDto,
} from '@shared/service-proxies/service-proxies';
import { NameDialogComponent, NameInput } from './name-dialog.component';
import { NamedList } from './named-list';

/** What a unit of each level can hold, as the server allows. */
const INSIDE: Record<GeoLevel, GeoLevel[]> = {
    [GeoLevel.Country]: [GeoLevel.Governorate],
    [GeoLevel.Governorate]: [GeoLevel.Markaz],
    [GeoLevel.Markaz]: [GeoLevel.City, GeoLevel.Village],
    [GeoLevel.City]: [GeoLevel.Area],
    [GeoLevel.Village]: [GeoLevel.Area],
    [GeoLevel.Area]: [],
};

/** The places where clinics can be, opened one inside the other. */
@Component({
    templateUrl: './areas.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent, PaginatorModule, TableFilterComponent],
})
export class AreasComponent extends NamedList<GeoUnitDto> {
    readonly GeoLevel = GeoLevel;
    /** From the country down to the one whose content is shown. */
    readonly path = signal<GeoUnitDto[]>([]);
    protected readonly service = inject(GeoUnitServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    canOpen(unit: GeoUnitDto): boolean {
        return INSIDE[unit.level].length > 0;
    }

    show(path: GeoUnitDto[]): void {
        this.path.set(path);
        this.data.set(null);
        this.clearFilters();
    }

    edit(unit?: GeoUnitDto): void {
        const parent = this.path().at(-1);
        const levels = parent ? INSIDE[parent.level] : [GeoLevel.Country];
        const input: NameInput = {
            nameAr: unit?.nameAr ?? '',
            nameEn: unit?.nameEn ?? '',
            sortOrder: 0,
            level: levels.length === 1 ? levels[0] : undefined,
        };
        const act = ({ nameAr, nameEn, level }: NameInput) =>
            unit
                ? this.service.update(new UpdateGeoUnitDto({ id: unit.id, parentId: unit.parentId, nameAr, nameEn }))
                : this.service.create(new CreateGeoUnitDto({ level, parentId: parent?.id, nameAr, nameEn }));
        const heading = unit ? this.l('EditArea') : this.l('NewArea');
        this.dialogs.open(NameDialogComponent, { heading, levels: unit ? [] : levels, input, act }, () =>
            this.reload()
        );
    }

    protected fetch(max: number, skip: number): Observable<GeoUnitDtoPagedResultDto> {
        const parentId = this.path().at(-1)?.id;
        return this.service.getAll(
            max,
            parentId,
            parentId ? undefined : GeoLevel.Country,
            this.keyword() || undefined,
            this.isActive,
            skip
        );
    }
}
