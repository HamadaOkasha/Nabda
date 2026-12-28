import { AppointmentPaymentReview, AppointmentPaymentStatus } from '@shared/service-proxies/service-proxies';

export const REVIEW_BADGES: Record<AppointmentPaymentReview, string> = {
    [AppointmentPaymentReview.Waiting]: 'badge-warning',
    [AppointmentPaymentReview.Accepted]: 'badge-success',
    [AppointmentPaymentReview.Rejected]: 'badge-danger',
};

export const PAYMENT_BADGES: Record<AppointmentPaymentStatus, string> = {
    [AppointmentPaymentStatus.Unpaid]: 'badge-secondary',
    [AppointmentPaymentStatus.PendingVerification]: 'badge-warning',
    [AppointmentPaymentStatus.PartiallyPaid]: 'badge-info',
    [AppointmentPaymentStatus.Paid]: 'badge-success',
    [AppointmentPaymentStatus.PartiallyRefunded]: 'badge-secondary',
    [AppointmentPaymentStatus.Refunded]: 'badge-secondary',
};
