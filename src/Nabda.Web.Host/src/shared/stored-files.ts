import { HttpClient } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { Observable } from 'rxjs';
import { tap } from 'rxjs/operators';
import { AppConsts } from '@shared/AppConsts';

/** Private files. The browser cannot open them by address, because each request carries the session's token. */
@Injectable({ providedIn: 'root' })
export class StoredFiles {
    private readonly http = inject(HttpClient);

    get(id: string): Observable<Blob> {
        return this.http.get(`${AppConsts.remoteServiceBaseUrl}/api/files/${encodeURIComponent(id)}`, {
            responseType: 'blob',
        });
    }

    download(id: string, name: string): Observable<Blob> {
        return this.get(id).pipe(
            tap((file) => {
                const link = document.createElement('a');
                link.href = URL.createObjectURL(file);
                link.download = `${name}.${file.type.split('/')[1]?.replace('jpeg', 'jpg') ?? 'bin'}`;
                link.click();
                setTimeout(() => URL.revokeObjectURL(link.href), 60000);
            })
        );
    }
}
