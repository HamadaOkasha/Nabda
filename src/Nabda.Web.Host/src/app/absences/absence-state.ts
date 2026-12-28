import { EmergencyAbsenceDto } from '@shared/service-proxies/service-proxies';

export type AbsenceState = 'Cancelled' | 'Coming' | 'Now' | 'Over';

export const ABSENCE_BADGES: Record<AbsenceState, string> = {
    Cancelled: 'badge-secondary',
    Coming: 'badge-info',
    Now: 'badge-danger',
    Over: 'badge-secondary',
};

export function absenceState({ isCancelled, startUtc, endUtc }: EmergencyAbsenceDto): AbsenceState {
    if (isCancelled) {
        return 'Cancelled';
    }
    const now = Date.now();
    if (startUtc.valueOf() > now) {
        return 'Coming';
    }
    return endUtc.valueOf() > now ? 'Now' : 'Over';
}
