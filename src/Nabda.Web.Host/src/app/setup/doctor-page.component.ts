import { ChangeDetectionStrategy, Component, computed, inject, Injector } from '@angular/core';
import { Observable } from 'rxjs';
import { tap } from 'rxjs/operators';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { LoadedPage } from '@shared/loaded-page';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { ChangeSlugInput, DoctorPageDto, DoctorPageServiceProxy } from '@shared/service-proxies/service-proxies';

/** The doctor's public page: its link, and the code that opens it. */
@Component({
    templateUrl: './doctor-page.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [...FORM_IMPORTS, LocalizePipe, PageStateComponent],
})
export class DoctorPageComponent extends LoadedPage<DoctorPageDto> {
    readonly qrCode = computed(() => `data:image/png;base64,${this.data()?.qrCode}`);
    slug = '';

    private readonly service = inject(DoctorPageServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    copy(): void {
        navigator.clipboard.writeText(this.data().url).then(
            () => this.notify.success(this.l('LinkCopied')),
            () => this.notify.warn(this.l('LinkNotCopied'))
        );
    }

    save(): void {
        // Printed codes keep working, but people type the new link
        this.ask('ChangeLinkQuestion', this.slug, () =>
            this.saveForm(this.service.changeSlug(new ChangeSlugInput({ slug: this.slug })))
        );
    }

    protected load(): Observable<DoctorPageDto> {
        return this.service.get().pipe(tap((page) => (this.slug = page.slug)));
    }
}
