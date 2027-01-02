import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { ContactLinksDto, PlatformSettingsServiceProxy } from '@shared/service-proxies/service-proxies';

/** How visitors reach Nabda, in the footer of the public site. Apart from the limits: each form saves only its own. */
@Component({
    selector: 'app-contact-links',
    templateUrl: './contact-links.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe, PageStateComponent],
})
export class ContactLinksComponent extends LoadedPage<ContactLinksDto> {
    readonly networks = [
        { name: 'Facebook', field: 'facebook', example: 'https://www.facebook.com/nabda' },
        { name: 'Instagram', field: 'instagram', example: 'https://www.instagram.com/nabda' },
        { name: 'TikTok', field: 'tikTok', example: 'https://www.tiktok.com/@nabda' },
        { name: 'YouTube', field: 'youTube', example: 'https://www.youtube.com/@nabda' },
    ] as const;
    private readonly service = inject(PlatformSettingsServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    save(): void {
        this.saveForm(this.service.updateContactLinks(this.data()));
    }

    protected load(): Observable<ContactLinksDto> {
        return this.service.getContactLinks();
    }
}
