import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { map } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    PlatformSettingDto,
    PlatformSettingsServiceProxy,
    UpdatePlatformSettingsInput,
} from '@shared/service-proxies/service-proxies';
import { ContactLinksComponent } from './contact-links.component';

interface Group {
    title: string;
    settings: PlatformSettingDto[];
}

/** The limits of the whole platform. The server says which, and how far each may go. */
@Component({
    templateUrl: './platform-settings.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, ContactLinksComponent, LocalizePipe, PageStateComponent],
})
export class PlatformSettingsComponent extends LoadedPage<Group[]> {
    private readonly service = inject(PlatformSettingsServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    labelOf({ name }: PlatformSettingDto): string {
        return 'Setting_' + name.replace(/\./g, '_');
    }

    save(): void {
        const settings = this.data().flatMap((group) => group.settings);
        this.saveForm(this.service.update(new UpdatePlatformSettingsInput({ settings })));
    }

    protected load(): Observable<Group[]> {
        return this.service.get().pipe(
            map(({ items }) => {
                const isOf = (part: string) => (setting: PlatformSettingDto) => setting.name.startsWith(`App.${part}.`);
                const isBooking = isOf('Booking');
                const isOtp = isOf('Otp');
                return [
                    { title: 'SettingGroup_Booking', settings: items.filter(isBooking) },
                    { title: 'SettingGroup_Otp', settings: items.filter(isOtp) },
                    { title: 'SettingGroup_Other', settings: items.filter((s) => !isBooking(s) && !isOtp(s)) },
                ];
            })
        );
    }
}
