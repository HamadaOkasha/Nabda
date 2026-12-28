import * as moment from 'moment-timezone';

const ZONE = 'Africa/Cairo';
const FORMAT = 'YYYY-MM-DD[T]HH:mm';

/** What a datetime-local field shows for a moment, on the clock in Egypt. */
export function toEgyptInput(instant?: moment.Moment): string {
    return instant ? moment.tz(instant.toDate(), ZONE).format(FORMAT) : '';
}

/** The moment that was typed, whatever the time zone of the device. */
export function fromEgyptInput(text: string): moment.Moment | undefined {
    return text ? moment.tz(text, FORMAT, ZONE).utc() : undefined;
}
