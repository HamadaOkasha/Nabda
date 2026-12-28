import { NoticeDto } from '@shared/service-proxies/service-proxies';

const APPOINTMENTS = ['NewBooking', 'MovedByPatient', 'CancelledByPatient'];

const PAGES: Record<string, string> = {
    NewReceipt: '/app/payments',
    RefundAsked: '/app/payments',
    PaymentToCheck: '/app/platform/payments',
    FinalReviewWaiting: '/app/platform/clinics',
    'Doctor.ClinicReady': '/app/home',
    'Doctor.DoctorApproved': '/app/home',
    'Doctor.SubscriptionRenewed': '/app/setup/subscription',
    'Doctor.SubscriptionEnding': '/app/setup/subscription',
    'Doctor.SubscriptionEnded': '/app/setup/subscription',
};

const REVIEWS = ['ApplicationToReview', 'DocumentToReview', 'ProfileChangeToReview'];

/** The appointment that opens in a dialog, or null if the notice opens a page. */
export function appointmentOf(notice: NoticeDto): number | null {
    return APPOINTMENTS.includes(notice.kind) ? notice.targetId : null;
}

export function pageOf(notice: NoticeDto): (string | number)[] {
    return REVIEWS.includes(notice.kind)
        ? ['/app/platform/reviews', notice.targetId]
        : // The rest is about the application and the documents of the doctor
          [PAGES[notice.kind] ?? '/app/application'];
}
