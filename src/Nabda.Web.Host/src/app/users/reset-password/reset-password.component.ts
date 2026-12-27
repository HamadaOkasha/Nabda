import { Component, OnInit, Injector, ChangeDetectorRef } from '@angular/core';
import { AppComponentBase } from '@shared/app-component-base';
import { UserServiceProxy, ResetPasswordDto } from '@shared/service-proxies/service-proxies';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { AbpModalHeaderComponent } from '../../../shared/components/modal/abp-modal-header.component';
import { AbpModalFooterComponent } from '../../../shared/components/modal/abp-modal-footer.component';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { FORM_IMPORTS } from '@shared/forms/form-imports';

@Component({
    selector: 'app-reset-password',
    templateUrl: './reset-password.component.html',
    standalone: true,
    imports: [...FORM_IMPORTS, AbpModalHeaderComponent, AbpModalFooterComponent, LocalizePipe],
})
export class ResetPasswordDialogComponent extends AppComponentBase implements OnInit {
    public isLoading = false;
    public resetPasswordDto: ResetPasswordDto;
    id: number;

    constructor(
        injector: Injector,
        private _userService: UserServiceProxy,
        public bsModalRef: BsModalRef,
        private cd: ChangeDetectorRef
    ) {
        super(injector);
    }

    ngOnInit() {
        this.isLoading = true;
        this.resetPasswordDto = new ResetPasswordDto();
        this.resetPasswordDto.userId = this.id;
        // Always 12 characters, above the server's 8 character minimum
        this.resetPasswordDto.newPassword = Array.from(crypto.getRandomValues(new Uint8Array(12)), (b) =>
            (b % 36).toString(36)
        ).join('');
        this.isLoading = false;
        this.cd.markForCheck();
    }

    public resetPassword(): void {
        this.isLoading = true;
        this._userService.resetPassword(this.resetPasswordDto).subscribe(
            () => {
                this.notify.info(this.l('PasswordReset'));
                this.bsModalRef.hide();
            },
            () => {
                this.isLoading = false;
                this.cd.markForCheck();
            }
        );
    }
}
