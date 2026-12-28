import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { MessageTextDto, MessageTextInput, MessageTextServiceProxy } from '@shared/service-proxies/service-proxies';
import { SetupDialogs } from '../setup/setup-dialogs.service';
import { MessageTextDialogComponent } from './message-text-dialog.component';

interface Group {
    title: string;
    texts: MessageTextDto[];
}

/** The SMS texts that patients and doctors get. */
@Component({
    templateUrl: './message-texts.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe, PageStateComponent],
})
export class MessageTextsComponent extends LoadedPage<Group[]> {
    private readonly service = inject(MessageTextServiceProxy);
    private readonly dialogs = inject(SetupDialogs);

    constructor(injector: Injector) {
        super(injector);
    }

    edit(message: MessageTextDto): void {
        this.dialogs.open(MessageTextDialogComponent, { current: message, text: message.text }, () => this.reload());
    }

    reset({ name, language, defaultText }: MessageTextDto): void {
        this.ask('RestoreDefaultQuestion', defaultText, () =>
            this.run(this.service.reset(new MessageTextInput({ name, language })))
        );
    }

    protected load(): Observable<Group[]> {
        return this.service.getAll().pipe(
            map(({ items }) => {
                const isPatients = (text: MessageTextDto) => text.name.startsWith('PatientMessage_');
                return [
                    { title: 'MessageGroup_Patients', texts: items.filter(isPatients) },
                    { title: 'MessageGroup_Doctors', texts: items.filter((text) => !isPatients(text)) },
                ];
            })
        );
    }
}
