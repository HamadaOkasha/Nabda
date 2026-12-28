import { Pipe, PipeTransform } from '@angular/core';
import { formatDay, formatInstant, formatTime } from '@shared/helpers/dates';

/** A day such as "2026-12-31". */
@Pipe({ name: 'day', standalone: true })
export class DayPipe implements PipeTransform {
    transform(day: string | undefined): string {
        return day ? formatDay(day) : '';
    }
}

/** A time of day such as "09:30:00". */
@Pipe({ name: 'clock', standalone: true })
export class ClockPipe implements PipeTransform {
    transform(time: string | undefined): string {
        return time ? formatTime(time) : '';
    }
}

/** A moment in time, on the clock in Egypt. */
@Pipe({ name: 'instant', standalone: true })
export class InstantPipe implements PipeTransform {
    transform(instant: { toDate(): Date } | undefined, withDay = true): string {
        return instant ? formatInstant(instant, withDay) : '';
    }
}
