import { DayOfWeek } from '@shared/service-proxies/service-proxies';

/** In the order used in Egypt. */
export const WEEK = [
    DayOfWeek.Saturday,
    DayOfWeek.Sunday,
    DayOfWeek.Monday,
    DayOfWeek.Tuesday,
    DayOfWeek.Wednesday,
    DayOfWeek.Thursday,
    DayOfWeek.Friday,
];

/** "17:30" of a time field, as the API writes it. */
export function toApiTime(time: string): string {
    return `${time.slice(0, 5)}:00`;
}
