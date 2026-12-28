import { AppointmentStatus } from '@shared/service-proxies/service-proxies';

export const STATUS_BADGES: Record<AppointmentStatus, string> = {
    [AppointmentStatus.Pending]: 'badge-warning',
    [AppointmentStatus.Confirmed]: 'badge-primary',
    [AppointmentStatus.ReschedulingPending]: 'badge-warning',
    [AppointmentStatus.Completed]: 'badge-success',
    [AppointmentStatus.CancelledByDoctor]: 'badge-secondary',
    [AppointmentStatus.CancelledByPatient]: 'badge-secondary',
    [AppointmentStatus.NoShow]: 'badge-danger',
};
