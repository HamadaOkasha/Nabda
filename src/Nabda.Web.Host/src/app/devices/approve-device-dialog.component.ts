import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ApproveDeviceDto,
    BranchDto,
    BranchServiceProxy,
    DeviceDto,
    OfflineDeviceServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Which branch a device takes along, and whether it may book. */
@Component({
    templateUrl: './approve-device-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalFooterComponent, AbpModalHeaderComponent, LocalizePipe],
})
export class ApproveDeviceDialogComponent extends SetupDialog implements OnInit {
    device: DeviceDto;
    readonly branches = signal<BranchDto[]>([]);
    readonly branchId = signal<number | null>(null);
    canBook = false;

    private readonly load = injectDialogLoad();
    private readonly service = inject(OfflineDeviceServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.branchId.set(this.device.branchId ?? null);
        this.canBook = this.device.canBook;
        this.load(this.branchService.getAll(100, 0), ({ items }) => this.branches.set(items));
    }

    save(): void {
        const branchId = this.branchId() ?? undefined;
        const canBook = !!branchId && this.canBook;
        this.submit(this.service.approve(new ApproveDeviceDto({ id: this.device.id, branchId, canBook })));
    }
}
