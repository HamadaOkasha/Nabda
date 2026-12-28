import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    BranchDto,
    BranchServiceProxy,
    CreateBranchDto,
    UpdateBranchDto,
} from '@shared/service-proxies/service-proxies';
import { AreaPickerComponent } from './area-picker.component';
import { SetupDialog } from './setup-dialog';

@Component({
    templateUrl: './branch-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, AreaPickerComponent, LocalizePipe],
})
export class BranchDialogComponent extends SetupDialog implements OnInit {
    /** None for a new one. */
    branch?: BranchDto;

    name = '';
    address = '';
    geoUnitId: number | null = null;
    phone = '';
    readonly latitude = signal<number | null>(null);
    readonly longitude = signal<number | null>(null);
    readonly locating = signal(false);
    readonly locationFailed = signal(false);
    readonly canLocate = 'geolocation' in navigator;

    private readonly service = inject(BranchServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        if (this.branch) {
            this.name = this.branch.name;
            this.address = this.branch.address;
            this.geoUnitId = this.branch.geoUnitId;
            this.phone = this.branch.phone ?? '';
            this.latitude.set(this.branch.latitude ?? null);
            this.longitude.set(this.branch.longitude ?? null);
        }
    }

    /** Only when asked: the browser wants the user's permission. */
    locate(): void {
        this.locating.set(true);
        this.locationFailed.set(false);
        navigator.geolocation.getCurrentPosition(
            ({ coords }) => {
                this.latitude.set(Number(coords.latitude.toFixed(6)));
                this.longitude.set(Number(coords.longitude.toFixed(6)));
                this.locating.set(false);
            },
            () => {
                this.locationFailed.set(true);
                this.locating.set(false);
            },
            { enableHighAccuracy: true, timeout: 15000 }
        );
    }

    save(): void {
        const content = {
            name: this.name,
            address: this.address,
            geoUnitId: this.geoUnitId,
            phone: this.phone || undefined,
            latitude: this.latitude() ?? undefined,
            longitude: this.longitude() ?? undefined,
        };
        this.submit(
            this.branch
                ? this.service.update(new UpdateBranchDto({ ...content, id: this.branch.id }))
                : this.service.create(new CreateBranchDto(content))
        );
    }
}
