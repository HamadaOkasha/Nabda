import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    MessageTextDto,
    MessageTextServiceProxy,
    UpdateMessageTextInput,
} from '@shared/service-proxies/service-proxies';
import { SetupDialog } from '../setup/setup-dialog';

@Component({
    templateUrl: './message-text-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class MessageTextDialogComponent extends SetupDialog {
    current: MessageTextDto;
    text = '';
    private readonly service = inject(MessageTextServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    /** An SMS with Arabic letters holds 70, and 67 when there are several. Names and links make it longer. */
    get parts(): number {
        const [one, many] = /[^\x20-\x7e\n]/.test(this.text) ? [70, 67] : [160, 153];
        return this.text.length <= one ? 1 : Math.ceil(this.text.length / many);
    }

    save(): void {
        const { name, language } = this.current;
        this.submit(this.service.update(new UpdateMessageTextInput({ name, language, text: this.text })));
    }
}
