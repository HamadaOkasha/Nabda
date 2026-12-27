import { AppConsts } from '@shared/AppConsts';
import { AuthSessionService } from '@shared/auth/auth-session.service';

declare const signalR: typeof import('@microsoft/signalr');

export class SignalRAspNetCoreHelper {
    static initSignalR(session: AuthSessionService, callback?: () => void): void {
        // The server reads the token from the address, as a WebSocket cannot send a header
        const queryString = () =>
            AppConsts.authorization.encryptedAuthTokenName + '=' + encodeURIComponent(session.encryptedAccessToken);

        abp.signalr = {
            autoConnect: true,
            connect: undefined,
            hubs: undefined,
            qs: queryString(),
            remoteServiceBaseUrl: AppConsts.remoteServiceBaseUrl,
            startConnection: undefined,
            url: '/signalr',
            // SignalR writes the address, token included, to the console at its default level
            withUrlOptions: { logger: signalR.LogLevel.Warning },
        };

        // The server closes a connection when its token expires: connect again with each new one
        abp.event.on('nabda.accessTokenChanged', () => {
            abp.signalr.qs = queryString();
            abp.signalr.hubs?.common?.stop().then(() => abp.signalr.connect());
        });

        const script = document.createElement('script');
        if (callback) {
            script.onload = () => {
                callback();
            };
        }
        script.src = AppConsts.appBaseUrl + '/assets/abp/abp.signalr-client.js';
        document.head.appendChild(script);
    }
}
