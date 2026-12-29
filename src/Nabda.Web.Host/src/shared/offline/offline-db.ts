import { DeviceRecord, MedicalRow, OfflineUserRecord, OperationRecord, PackageRecord } from './offline-types';

const NAME = 'nabda-offline';

/** The keys in the store for single things. */
interface Meta {
    device: DeviceRecord;
    /** What the application starts with if the server cannot be asked: texts and language. */
    snapshot: unknown;
    sequence: number;
    /** The last queue number of each session and day. */
    counters: Record<string, number>;
}

interface Stores {
    meta: Meta[keyof Meta];
    users: OfflineUserRecord;
    packages: PackageRecord;
    medical: MedicalRow;
    operations: OperationRecord;
}

export type StoreName = keyof Stores;
const STORES: StoreName[] = ['meta', 'users', 'packages', 'medical', 'operations'];

let opening: Promise<IDBDatabase> | null = null;

function open(): Promise<IDBDatabase> {
    opening ??= new Promise<IDBDatabase>((resolve, reject) => {
        const request = indexedDB.open(NAME, 1);
        request.onupgradeneeded = () => {
            const db = request.result;
            db.createObjectStore('meta');
            for (const store of ['users', 'packages', 'medical']) {
                db.createObjectStore(store, { keyPath: 'userId' });
            }
            db.createObjectStore('operations', { keyPath: 'id' });
        };
        request.onsuccess = () => {
            request.result.onclose = () => (opening = null);
            resolve(request.result);
        };
        request.onerror = () => {
            opening = null;
            reject(request.error);
        };
    });
    return opening;
}

/**
 * All that is written in it is saved, or nothing is. Only requests to the database may be made in it: it ends by itself
 * as soon as it waits for anything else.
 */
export async function transact(stores: StoreName[], work: (tx: IDBTransaction) => void): Promise<void> {
    const db = await open();
    return new Promise<void>((resolve, reject) => {
        // Strict: on the disk before the user is told that it is saved, also if the power goes off
        const tx = db.transaction(stores, 'readwrite', { durability: 'strict' });
        tx.oncomplete = () => resolve();
        tx.onerror = tx.onabort = () => reject(tx.error);
        work(tx);
    });
}

async function read<T>(store: StoreName, request: (store: IDBObjectStore) => IDBRequest): Promise<T> {
    const db = await open();
    return new Promise<T>((resolve, reject) => {
        const asked = request(db.transaction(store).objectStore(store));
        asked.onsuccess = () => resolve(asked.result);
        asked.onerror = () => reject(asked.error);
    });
}

export function getMeta<K extends keyof Meta>(key: K): Promise<Meta[K] | undefined> {
    return read('meta', (store) => store.get(key));
}

export function putMeta<K extends keyof Meta>(key: K, value: Meta[K]): Promise<void> {
    return transact(['meta'], (tx) => tx.objectStore('meta').put(value, key));
}

/** Changes the device as it is now, not as it was when a request to the server began. */
export async function updateDevice(change: Partial<DeviceRecord>): Promise<void> {
    await transact(['meta'], (tx) => {
        const store = tx.objectStore('meta');
        const request = store.get('device');
        request.onsuccess = () => request.result && store.put({ ...request.result, ...change }, 'device');
    });
}

export async function updateUser(userId: number, change: (user: OfflineUserRecord) => void): Promise<void> {
    await transact(['users'], (tx) => changeUser(tx, userId, change));
}

export function changeUser(tx: IDBTransaction, userId: number, change: (user: OfflineUserRecord) => void): void {
    const store = tx.objectStore('users');
    const request = store.get(userId);
    request.onsuccess = () => {
        if (request.result) {
            change(request.result);
            store.put(request.result);
        }
    };
}

export function getRow<S extends Exclude<StoreName, 'meta'>>(
    store: S,
    key: number | string
): Promise<Stores[S] | undefined> {
    return read(store, (s) => s.get(key));
}

export function getRows<S extends Exclude<StoreName, 'meta'>>(store: S): Promise<Stores[S][]> {
    return read(store, (s) => s.getAll());
}

/** Empties it, keys included. Deleting the database would wait for the other tabs. */
export function wipeAll(): Promise<void> {
    return transact(STORES, (tx) => STORES.forEach((store) => tx.objectStore(store).clear()));
}
