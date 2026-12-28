import { ChangeDetectionStrategy, Component, inject, Injector } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PaginatorModule } from 'primeng/paginator';
import { Observable } from 'rxjs';
import { appModuleAnimation } from '@shared/animations/routerTransition';
import { PageStateComponent } from '@shared/components/page/page-state.component';
import { PagedPage } from '@shared/paged-page';
import { InstantPipe } from '@shared/pipes/dates.pipe';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    DoctorReviewItemDto,
    DoctorReviewItemDtoPagedResultDto,
    DoctorReviewKind,
    DoctorReviewServiceProxy,
} from '@shared/service-proxies/service-proxies';

/** Applications, documents and changes that wait for the platform, the oldest first. */
@Component({
    templateUrl: './reviews.component.html',
    animations: [appModuleAnimation()],
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [InstantPipe, LocalizePipe, PageStateComponent, PaginatorModule, RouterLink],
})
export class ReviewsComponent extends PagedPage<DoctorReviewItemDto> {
    readonly DoctorReviewKind = DoctorReviewKind;
    private readonly service = inject(DoctorReviewServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    protected fetch(max: number, skip: number): Observable<DoctorReviewItemDtoPagedResultDto> {
        return this.service.getWaiting(max, skip);
    }
}
