import { ChangeDetectionStrategy, Component, inject, Injector, OnDestroy, OnInit } from '@angular/core';
import { from } from 'rxjs';
import { tap } from 'rxjs/operators';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { OfflineSession } from '@shared/offline/offline-session';
import { OfflineRecord, OfflineVisit, OfflineVisitText } from '@shared/offline/offline-types';
import { OfflineItem } from '@shared/offline/offline-view';
import { OfflineWork } from '@shared/offline/offline-work';
import { DayPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { AppointmentVisitDto, MedicalVisitDto } from '@shared/service-proxies/service-proxies';
import { MedicalTextsComponent } from '../medical/medical-texts.component';
import { VisitDialogComponent } from '../medical/visit-dialog.component';

/** Writing about a visit without internet. What was typed is saved too if the data are locked meanwhile. */
@Component({
    templateUrl: '../medical/visit-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalFooterComponent,
        AbpModalHeaderComponent,
        DayPipe,
        LocalizePipe,
        MedicalTextsComponent,
        PulseLoaderComponent,
    ],
})
export class OfflineVisitDialogComponent extends VisitDialogComponent implements OnInit, OnDestroy {
    item: OfflineItem;
    record: OfflineRecord | undefined;
    visit: OfflineVisit | undefined;

    private readonly work = inject(OfflineWork);
    private readonly session = inject(OfflineSession);
    private readonly saveTyped: () => Promise<void>;

    constructor(injector: Injector) {
        super(injector);
        this.saveTyped = async () => {
            if (this.isTyped && !this.saving()) {
                await this.store();
            }
        };
    }

    override ngOnInit(): void {
        const { item, record } = this;
        this.show({
            patientId: item.patientId,
            patientName: item.patientName,
            allergies: record?.allergies,
            chronicDiseases: record?.chronicDiseases,
            currentMedications: record?.currentMedications,
            canWrite: true,
            lastFollowUpDate: item.lastFollowUpDate ?? '',
            visit: (this.visit ?? { date: item.date, versionNumber: 0 }) as unknown as MedicalVisitDto,
        } as AppointmentVisitDto);
        this.session.beforeLock.add(this.saveTyped);
    }

    ngOnDestroy(): void {
        this.session.beforeLock.delete(this.saveTyped);
    }

    override save(): void {
        const { versionNumber, medicines, ...texts } = this.written();
        if (!medicines.length && !Object.values(texts).some((text) => text?.trim())) {
            this.message.error(this.l('MedicalVisitEmpty'));
            return;
        }
        const failed = () => this.message.error(this.l('OfflineSaveFailed'));
        this.submit(from(this.store()).pipe(tap({ error: failed })), 'SavedOnThisDevice');
    }

    private store(): Promise<void> {
        return this.work.saveVisit(this.item, this.written() as OfflineVisitText);
    }
}
