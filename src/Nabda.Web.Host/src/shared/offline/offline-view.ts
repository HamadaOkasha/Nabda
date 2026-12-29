import {
    AppointmentSource,
    AppointmentStatus,
    AppointmentType,
    OfflineOperationType,
    QueueStatus,
} from '@shared/service-proxies/service-proxies';
import {
    OfflineAppointment,
    OfflineOperation,
    OfflinePackage,
    OfflinePlace,
    OfflineRecord,
    OfflineSession,
    OfflineVisit,
} from './offline-types';

/** How many others are called before someone who did not answer is called again, and how often they are called. */
const CALLS_BEFORE_SECOND_TRY = 2;
const MAX_SKIPS = 2;

export interface OfflineItem extends OfflineAppointment {
    /** The ID of the appointment, or that of the operation that booked it. */
    key: string;
    bookingOperationId?: string;
}

export interface OfflineView {
    sessions: OfflineSession[];
    items: OfflineItem[];
    places: OfflinePlace[];
    records: OfflineRecord[];
}

/** Which steps are possible, as in QueueManager on the server. */
const STEPS: Partial<Record<QueueStatus, QueueStatus[]>> = {
    [QueueStatus.Waiting]: [QueueStatus.Called, QueueStatus.InConsultation, QueueStatus.Left],
    [QueueStatus.Called]: [QueueStatus.InConsultation, QueueStatus.Skipped, QueueStatus.Left, QueueStatus.Waiting],
    [QueueStatus.Skipped]: [QueueStatus.Called, QueueStatus.InConsultation, QueueStatus.Left, QueueStatus.Waiting],
    [QueueStatus.InConsultation]: [QueueStatus.Completed, QueueStatus.Waiting],
    [QueueStatus.Left]: [QueueStatus.Waiting],
};

/**
 * What was downloaded, with everything on top that was done since. The server does the same again with its own rules, so
 * this only has to show the likely result.
 * @param booked The appointments that offline bookings have become.
 */
export function buildView(
    content: OfflinePackage,
    records: OfflineRecord[],
    operations: OfflineOperation[],
    booked: Record<string, number>
): OfflineView {
    const view: OfflineView = {
        sessions: content.sessions.map((session) => ({ ...session })),
        items: content.appointments.map((appointment) => ({
            ...appointment,
            // They were called just before they were skipped
            skippedTime: appointment.calledTime,
            key: String(appointment.appointmentId),
        })),
        places: content.places ?? [],
        records: records.map((record) => ({ ...record, visits: [...record.visits] })),
    };
    for (const operation of operations) {
        if (operation.type === OfflineOperationType.Book) {
            book(view, operation, content);
            continue;
        }
        const item = findItem(view, operation, booked);
        if (item) {
            change(view, item, operation);
        }
    }
    return view;
}

export function findItem(
    view: OfflineView,
    operation: Pick<OfflineOperation, 'appointmentId' | 'bookingOperationId'>,
    booked: Record<string, number>
): OfflineItem | undefined {
    const id = operation.appointmentId ?? booked[operation.bookingOperationId];
    return view.items.find((item) => (id && item.appointmentId === id) || item.key === operation.bookingOperationId);
}

/** The patients of one session in the order in which they are called, as in QueueOrder on the server. */
export function orderQueue(items: OfflineItem[], lateAfterMinutes: number, now: number): OfflineItem[] {
    const time = (text?: string | null) => (text ? Date.parse(text) : 0);
    const keyOf = (item: OfflineItem): [number, number] => {
        const arrived = time(item.checkInTime);
        if (item.status === QueueStatus.Skipped) {
            const since = time(item.skippedTime);
            const called = items.filter((other) => other !== item && time(other.calledTime) > since).length;
            return [called >= CALLS_BEFORE_SECOND_TRY ? 1 : 5, since];
        }
        if (item.isUrgent) {
            return [0, arrived];
        }
        if (item.source === AppointmentSource.WalkIn) {
            return [3, arrived];
        }
        const start = time(item.startUtc);
        if (!start || arrived > start + lateAfterMinutes * 60_000) {
            return [2, arrived];
        }
        return [start <= now ? 2 : 4, start];
    };
    return items
        .filter((item) => item.status === QueueStatus.Waiting || item.status === QueueStatus.Skipped)
        .map((item) => ({ item, key: keyOf(item) }))
        .sort((a, b) => a.key[0] - b.key[0] || a.key[1] - b.key[1])
        .map(({ item }) => item);
}

function change(view: OfflineView, item: OfflineItem, operation: OfflineOperation): void {
    const at = operation.executedAt;
    switch (operation.type) {
        case OfflineOperationType.CheckIn:
            if (item.status == null || item.status === QueueStatus.Left) {
                item.status = QueueStatus.Waiting;
                item.checkInTime = at;
                item.skipCount = 0;
                item.queueNumber = `F${operation.queueNumber}`;
            } else if (!item.queueNumber?.startsWith('F')) {
                // Otherwise the first one stays: it is what the patient was told
                item.queueNumber = `F${operation.queueNumber}`;
            }
            break;
        case OfflineOperationType.Call:
            move(item, QueueStatus.Called, at);
            break;
        case OfflineOperationType.Skip:
            if (item.status === QueueStatus.Called) {
                item.skipCount++;
                item.skippedTime = at;
                move(item, item.skipCount >= MAX_SKIPS ? QueueStatus.Left : QueueStatus.Skipped, at);
            }
            break;
        case OfflineOperationType.Leave:
            move(item, QueueStatus.Left, at);
            break;
        case OfflineOperationType.ReturnToWaiting:
            move(item, QueueStatus.Waiting, at);
            break;
        case OfflineOperationType.SetUrgent:
            item.urgentReason = operation.urgentReason;
            item.isUrgent = !!operation.urgentReason;
            break;
        case OfflineOperationType.Start:
            item.status ??= QueueStatus.Waiting; // The reception has not said yet that they are here
            item.checkInTime ??= at;
            move(item, QueueStatus.InConsultation, at);
            break;
        case OfflineOperationType.Finish:
            move(item, QueueStatus.Completed, at);
            item.appointmentStatus = AppointmentStatus.Completed;
            break;
        case OfflineOperationType.CashPayment:
            item.paid = (item.paid ?? 0) + operation.amount;
            break;
        case OfflineOperationType.SaveVisit:
            saveVisit(view, item, operation);
            break;
    }
}

function move(item: OfflineItem, to: QueueStatus, at: string): void {
    if (!STEPS[item.status]?.includes(to)) {
        return;
    }
    item.status = to;
    if (to === QueueStatus.Called) {
        item.calledTime = at;
    } else if (to === QueueStatus.InConsultation) {
        item.calledTime ??= at;
    } else if (to === QueueStatus.Waiting) {
        item.calledTime = null;
    }
}

function saveVisit(view: OfflineView, item: OfflineItem, operation: OfflineOperation): void {
    const visit: OfflineVisit = {
        ...operation.visit,
        versionNumber: operation.visit.versionNumber + 1,
        appointmentId: item.appointmentId,
        bookingOperationId: item.bookingOperationId,
        date: item.date,
    };
    let record = view.records.find((r) =>
        item.patientId ? r.patientId === item.patientId : ofItem(r.visits[0], item)
    );
    if (!record) {
        record = { patientId: item.patientId, visits: [] };
        view.records.push(record);
    }
    record.visits = [visit, ...record.visits.filter((other) => !ofItem(other, item))];
}

function isSameTime(first?: string | null, second?: string | null): boolean {
    return first && second ? Date.parse(first) === Date.parse(second) : !first && !second;
}

export function ofItem(visit: OfflineVisit | undefined, item: OfflineItem): boolean {
    return (
        !!visit &&
        ((!!item.appointmentId && visit.appointmentId === item.appointmentId) ||
            (!!item.bookingOperationId && visit.bookingOperationId === item.bookingOperationId))
    );
}

function book(view: OfflineView, operation: OfflineOperation, content: OfflinePackage): void {
    const { booking } = operation;
    const service = content.services?.find((s) => s.id === booking.serviceId);
    const ofSession = (other: { scheduleSessionId: number }, date: string) =>
        other.scheduleSessionId === booking.scheduleSessionId && date === booking.sessionDate;
    const place = view.places.find(
        (p) =>
            p.serviceId === booking.serviceId && ofSession(p, p.sessionDate) && isSameTime(p.startUtc, booking.startUtc)
    );
    view.items.push({
        key: operation.id,
        bookingOperationId: operation.id,
        appointmentId: null,
        appointmentStatus: AppointmentStatus.Confirmed,
        source: booking.isWalkIn ? AppointmentSource.WalkIn : AppointmentSource.Reception,
        type: AppointmentType.Regular,
        patientId: null,
        patientName: booking.fullName,
        patientPhone: booking.phoneNumber,
        serviceName: (document.documentElement.lang === 'en' && service?.nameEn) || (service?.nameAr ?? ''),
        scheduleSessionId: booking.scheduleSessionId,
        sessionDate: booking.sessionDate,
        date: place?.date ?? booking.sessionDate,
        startTime: place?.startTime,
        startUtc: booking.startUtc,
        isUrgent: false,
        skipCount: 0,
        price: service?.price,
        paid: 0,
    });
    const session = view.sessions.find((s) => ofSession(s, s.date));
    if (session) {
        session.freePlaces--;
    }
    if (place?.startUtc) {
        // The doctor is in one place at a time, whatever the session
        const overlaps = (p: OfflinePlace) =>
            !!p.startUtc &&
            Date.parse(p.startUtc) < Date.parse(place.blockedUntilUtc) &&
            Date.parse(place.startUtc) < Date.parse(p.blockedUntilUtc);
        view.places = view.places.filter((p) => !overlaps(p));
    }
    if (session && session.freePlaces <= 0) {
        view.places = view.places.filter((p) => !ofSession(p, p.sessionDate));
    }
}
