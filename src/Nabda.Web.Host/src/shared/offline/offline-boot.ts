import { AppConsts } from '@shared/AppConsts';
import { getMeta, getRows, putMeta } from './offline-db';
import { OfflineDevice } from './offline-device';

/** What the application needs of the server's configuration to show a page: the texts, the language and the clock. */
type Configuration = Pick<typeof abp, 'localization' | 'clock' | 'timing'>;

type Snapshot = Configuration & {
    addresses: { appBaseUrl: string; publicSiteUrl: string; remoteServiceBaseUrl: string };
};

let latest: Snapshot | null = null;

export function isOfflinePage(baseHref: string): boolean {
    return new RegExp(`^${baseHref}offline(/|$)`).test(location.pathname);
}

/** For the next start without internet. Only in a browser that is registered for it. */
export async function saveSnapshot({ localization, clock, timing }: Configuration): Promise<void> {
    const { appBaseUrl, publicSiteUrl, remoteServiceBaseUrl } = AppConsts;
    const addresses = { appBaseUrl, publicSiteUrl, remoteServiceBaseUrl };
    latest = JSON.parse(JSON.stringify({ localization, clock, timing, addresses }));
    await keepSnapshot();
}

/** Call it when the browser has just been registered: it may be offline before the next start. */
export async function keepSnapshot(): Promise<void> {
    if (latest && OfflineDevice.isSupported && (await getMeta('device'))) {
        await putMeta('snapshot', latest);
    }
}

export async function loadSnapshot(): Promise<Snapshot | null> {
    return OfflineDevice.isSupported ? (((await getMeta('snapshot').catch(() => null)) as Snapshot) ?? null) : null;
}

/** Whether somebody can go on here although the server does not answer. */
export async function canStartOffline(): Promise<boolean> {
    return !!(await loadSnapshot()) && (await getRows('users')).length > 0;
}

/** Whether a request failed because there is no way to the server, not because the server refused it. */
export function isUnreachable(error: unknown): boolean {
    return [0, 502, 503, 504].includes((error as { status?: number })?.status);
}
