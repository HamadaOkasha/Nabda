import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    ClosePersonalDataRequestInput,
    CreatePersonalDataRequestInput,
    PersonalDataRequestDto,
    PersonalDataRequestKind,
    PrivacyServiceProxy,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

/** Writes down a request, or the answer to one. */
@Component({
    templateUrl: './data-request-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class DataRequestDialogComponent extends SetupDialog {
    /** Null for a new one. */
    request?: PersonalDataRequestDto;

    readonly PersonalDataRequestKind = PersonalDataRequestKind;
    readonly kinds = [
        PersonalDataRequestKind.Copy,
        PersonalDataRequestKind.Correct,
        PersonalDataRequestKind.Delete,
        PersonalDataRequestKind.WithdrawConsent,
    ];
    answer = '';
    fullName = '';
    phoneNumber = '';
    kind = PersonalDataRequestKind.Copy;
    details = '';
    private readonly service = inject(PrivacyServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        const { answer, fullName, phoneNumber, kind, details } = this;
        this.submit(
            this.request
                ? this.service.closeRequest(new ClosePersonalDataRequestInput({ id: this.request.id, answer }))
                : this.service.createRequest(
                      new CreatePersonalDataRequestInput({ fullName, phoneNumber, kind, details })
                  )
        );
    }
}
