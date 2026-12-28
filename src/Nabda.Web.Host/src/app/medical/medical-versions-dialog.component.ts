import { ChangeDetectionStrategy, Component, inject, Injector, OnInit, signal } from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { Observable } from 'rxjs';
import { AppComponentBase } from '@shared/app-component-base';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MedicalRecordVersionDto, MedicalVisitVersionDto } from '@shared/service-proxies/service-proxies';
import { MedicalTextsComponent } from './medical-texts.component';

type Version = MedicalRecordVersionDto | MedicalVisitVersionDto;

/** All that was ever saved, the last first: nothing is overwritten. */
@Component({
    template: `
        <abp-modal-header [title]="'MedicalVersions' | localize" (onCloseClick)="bsModalRef.hide()"></abp-modal-header>
        <div class="modal-body">
            @if (versions(); as list) {
                <ol class="history">
                    @for (version of list; track version.versionNumber) {
                        <li>
                            <strong>{{ 'MedicalVersion' | localize: version.versionNumber }}</strong>
                            <span class="text-muted">
                                {{ version.time | instant }}
                                @if (version.userName) {
                                    -
                                    <bdi>{{ version.userName }}</bdi>
                                }
                            </span>
                            @if (reasonOf(version); as reason) {
                                <p class="mb-1">{{ 'VisitWasVoided' | localize: reason }}</p>
                            }
                            <app-medical-texts [of]="version"></app-medical-texts>
                        </li>
                    }
                </ol>
            } @else {
                <div class="text-center"><app-pulse-loader></app-pulse-loader></div>
            }
        </div>
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [AbpModalHeaderComponent, InstantPipe, LocalizePipe, MedicalTextsComponent, PulseLoaderComponent],
})
export class MedicalVersionsDialogComponent extends AppComponentBase implements OnInit {
    source: Observable<{ items?: Version[] }>;

    readonly bsModalRef = inject(BsModalRef);
    readonly versions = signal<Version[] | null>(null);
    private readonly load = injectDialogLoad();

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(this.source, ({ items }) => this.versions.set(items));
    }

    reasonOf(version: Version): string | undefined {
        return 'voidReason' in version ? version.voidReason : undefined;
    }
}
