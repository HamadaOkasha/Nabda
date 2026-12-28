import { Envelope, OfflineUserRecord, Sealed } from './offline-types';

const PIN_ROUNDS = 600_000;
const AES = 'AES-GCM';
const RSA = { name: 'RSA-OAEP', modulusLength: 2048, publicExponent: new Uint8Array([1, 0, 1]), hash: 'SHA-256' };

type Bytes = Uint8Array<ArrayBuffer>;

const encode = (text: string): Bytes => new TextEncoder().encode(text) as Bytes;
const random = (length: number): Bytes => crypto.getRandomValues(new Uint8Array(length));

export function toBase64(data: ArrayBuffer): string {
    return btoa(String.fromCharCode(...new Uint8Array(data)));
}

function fromBase64(text: string): Bytes {
    return Uint8Array.from(atob(text), (c) => c.charCodeAt(0));
}

/** The keys of this browser. They can be used here, but not read, not even by this application. */
export async function createDeviceKeys(): Promise<{ sign: CryptoKeyPair; wrap: CryptoKey; publicKey: string }> {
    const sign = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, false, ['sign', 'verify']);
    const wrap = await crypto.subtle.generateKey({ name: AES, length: 256 }, false, ['encrypt', 'decrypt']);
    return { sign, wrap, publicKey: toBase64(await crypto.subtle.exportKey('spki', sign.publicKey)) };
}

export async function sign(key: CryptoKey, text: string): Promise<string> {
    return toBase64(await crypto.subtle.sign({ name: 'ECDSA', hash: 'SHA-256' }, key, encode(text)));
}

export function importKey(raw: Bytes): Promise<CryptoKey> {
    return crypto.subtle.importKey('raw', raw, AES, false, ['encrypt', 'decrypt']);
}

/** @param place What it is and whose, so that it opens only there. */
async function encrypt(key: CryptoKey, data: Bytes, place: string): Promise<Sealed> {
    const iv = random(12);
    return { iv, data: await crypto.subtle.encrypt({ name: AES, iv, additionalData: encode(place) }, key, data) };
}

/** @throws If the key is another one, or anything was changed. */
async function decrypt(key: CryptoKey, { iv, data }: Sealed, place: string): Promise<Bytes> {
    return new Uint8Array(await crypto.subtle.decrypt({ name: AES, iv, additionalData: encode(place) }, key, data));
}

export function seal(key: CryptoKey, value: unknown, place: string): Promise<Sealed> {
    return encrypt(key, encode(JSON.stringify(value)), place);
}

export async function unseal<T>(key: CryptoKey, sealed: Sealed, place: string): Promise<T> {
    return JSON.parse(new TextDecoder().decode(await decrypt(key, sealed, place)));
}

/** For a user who has not entered the PIN: whoever knows it can open this later. */
export async function sealFor(publicKey: CryptoKey, value: unknown, place: string): Promise<Envelope> {
    const raw = random(32);
    const sealed = await seal(await importKey(raw), value, place);
    return { ...sealed, key: await crypto.subtle.encrypt({ name: RSA.name }, publicKey, raw) };
}

export async function unsealEnvelope<T>(privateKey: CryptoKey, envelope: Envelope, place: string): Promise<T> {
    const raw = new Uint8Array(await crypto.subtle.decrypt({ name: RSA.name }, privateKey, envelope.key));
    return unseal<T>(await importKey(raw), envelope, place);
}

async function pinKey(pin: string, salt: Bytes): Promise<CryptoKey> {
    const base = await crypto.subtle.importKey('raw', encode(pin), 'PBKDF2', false, ['deriveKey']);
    return crypto.subtle.deriveKey(
        { name: 'PBKDF2', hash: 'SHA-256', salt, iterations: PIN_ROUNDS },
        base,
        { name: AES, length: 256 },
        false,
        ['encrypt', 'decrypt']
    );
}

/** Under the PIN and the key of this browser: without the browser nobody can try all PINs. */
export async function wrapWithPin(
    raw: Bytes,
    pin: string,
    deviceKey: CryptoKey,
    userId: number
): Promise<OfflineUserRecord['pin']> {
    const salt = random(16);
    const inner = await encrypt(await pinKey(pin, salt), raw, `pin|${userId}`);
    const outer = await encrypt(deviceKey, new Uint8Array(inner.data), `pin|${userId}`);
    return { ...outer, salt, innerIv: inner.iv, wrong: 0 };
}

/** @returns Null for a wrong PIN. */
export async function unwrapWithPin(
    wrapped: OfflineUserRecord['pin'],
    pin: string,
    deviceKey: CryptoKey,
    userId: number
): Promise<Bytes | null> {
    const inner = await decrypt(deviceKey, wrapped, `pin|${userId}`);
    const key = await pinKey(pin, wrapped.salt);
    return decrypt(key, { iv: wrapped.innerIv, data: inner.buffer }, `pin|${userId}`).catch(() => null);
}

/** A new key for the data of a user, with the pair that others can lock but only this key can open. */
export async function createUserKeys(
    userId: number
): Promise<{ raw: Bytes; publicKey: CryptoKey; privateKey: Sealed }> {
    const raw = random(32);
    const pair = await crypto.subtle.generateKey(RSA, true, ['encrypt', 'decrypt']);
    const pkcs8 = new Uint8Array(await crypto.subtle.exportKey('pkcs8', pair.privateKey));
    return {
        raw,
        publicKey: pair.publicKey,
        privateKey: await encrypt(await importKey(raw), pkcs8, `private|${userId}`),
    };
}

export async function openPrivateKey(key: CryptoKey, sealed: Sealed, userId: number): Promise<CryptoKey> {
    const pkcs8 = await decrypt(key, sealed, `private|${userId}`);
    return crypto.subtle.importKey('pkcs8', pkcs8, { name: RSA.name, hash: RSA.hash }, false, ['decrypt']);
}

/** @param recoveryKey From the server, in Base64. */
export async function wrapBackup(raw: Bytes, recoveryKey: string, userId: number): Promise<Sealed> {
    return encrypt(await importKey(fromBase64(recoveryKey)), raw, `backup|${userId}`);
}

export async function unwrapBackup(backup: Sealed, recoveryKey: string, userId: number): Promise<Bytes | null> {
    return decrypt(await importKey(fromBase64(recoveryKey)), backup, `backup|${userId}`).catch(() => null);
}
