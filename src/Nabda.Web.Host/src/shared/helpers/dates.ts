/**
 * The API sends days and times of day as plain texts in Egypt's time: "2026-12-31" and "09:30:00".
 * They are shown as they are, whatever the time zone of the device.
 */
const EGYPT = 'Africa/Cairo';

function locale(): string {
    // Latin digits, as in the rest of Nabda
    return abp.localization.currentLanguage?.name === 'ar' ? 'ar-EG-u-nu-latn' : 'en-GB';
}

function format(date: Date, options: Intl.DateTimeFormatOptions): string {
    return new Intl.DateTimeFormat(locale(), options).format(date);
}

/** The day in Egypt, today unless another moment is given, such as "2026-12-31". */
export function today(now = new Date()): string {
    return new Intl.DateTimeFormat('en-CA', {
        timeZone: EGYPT,
        year: 'numeric',
        month: '2-digit',
        day: '2-digit',
    }).format(now);
}

export function addDays(day: string, count: number): string {
    const date = new Date(`${day}T00:00:00Z`);
    date.setUTCDate(date.getUTCDate() + count);
    return date.toISOString().slice(0, 10);
}

/** 29 February becomes the 28th in a year without it, as on the server. */
export function addYears(day: string, count: number): string {
    const year = Number(day.slice(0, 4)) + count;
    const isLeap = new Date(Date.UTC(year, 1, 29)).getUTCMonth() === 1;
    return `${year}${day.slice(4) === '-02-29' && !isLeap ? '-02-28' : day.slice(4)}`;
}

/** Whole days from one day to the other. */
export function daysBetween(from: string, to: string): number {
    return Math.round((Date.parse(`${to}T00:00:00Z`) - Date.parse(`${from}T00:00:00Z`)) / 86400000);
}

/** False for a day that does not exist, such as one typed into the address bar. */
export function isDay(text: string): boolean {
    return /^20\d\d-\d\d-\d\d$/.test(text) && !isNaN(Date.parse(`${text}T00:00:00Z`)) && addDays(text, 0) === text;
}

/** "Thursday 31 December", with the year if it is another one. */
export function formatDay(day: string): string {
    return format(new Date(`${day}T00:00:00Z`), {
        timeZone: 'UTC',
        weekday: 'long',
        day: 'numeric',
        month: 'long',
        year: day.slice(0, 4) === today().slice(0, 4) ? undefined : 'numeric',
    });
}

export function formatMonth(year: number, month: number): string {
    return format(new Date(Date.UTC(year, month - 1, 1)), { timeZone: 'UTC', month: 'long', year: 'numeric' });
}

/** 0 for Sunday, as in the API. */
export function formatWeekday(dayOfWeek: number): string {
    // 4 January 2026 was a Sunday
    return format(new Date(Date.UTC(2026, 0, 4 + dayOfWeek)), { timeZone: 'UTC', weekday: 'long' });
}

/** "9:30 am" from "09:30:00". */
export function formatTime(time: string): string {
    return format(new Date(`2026-01-01T${time.slice(0, 5)}:00Z`), {
        timeZone: 'UTC',
        hour: 'numeric',
        minute: '2-digit',
        hour12: true,
    });
}

/** A moment, as the clock in Egypt showed it. */
export function formatInstant(instant: { toDate(): Date }, withDay = true): string {
    return format(instant.toDate(), {
        timeZone: EGYPT,
        ...(withDay ? { day: 'numeric', month: 'short', year: 'numeric' } : {}),
        hour: 'numeric',
        minute: '2-digit',
        hour12: true,
    });
}
