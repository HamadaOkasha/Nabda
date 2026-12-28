import { ChangeDetectionStrategy, Component, effect, inject, input, signal } from '@angular/core';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import { StoredFiles } from '@shared/stored-files';

/** A doctor's photo, or a drawing of a person when there is none. */
@Component({
    selector: 'app-stored-photo',
    template: `
        <img [src]="address() || 'assets/img/user.png'" [alt]="'Photo' | localize" />
    `,
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [LocalizePipe],
})
export class StoredPhotoComponent {
    readonly fileId = input<string>();
    readonly address = signal<string | null>(null);
    private readonly files = inject(StoredFiles);

    constructor() {
        effect((onCleanup) => {
            const id = this.fileId();
            if (!id) {
                return;
            }
            let address: string;
            const loading = this.files.get(id).subscribe({
                next: (photo) => {
                    address = URL.createObjectURL(photo);
                    this.address.set(address);
                },
                error: () => {},
            });
            onCleanup(() => {
                loading.unsubscribe();
                this.address.set(null);
                if (address) {
                    URL.revokeObjectURL(address);
                }
            });
        });
    }
}
