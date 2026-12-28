import {
    AppointmentSource,
    AppointmentStatus,
    AppointmentType,
    DeviceStatus,
    Gender,
    MedicineDto,
    OfflineOperationType,
    ProcedureRequirementDto,
    QueueStatus,
    ScheduleMode,
} from '@shared/service-proxies/service-proxies';

// The answers of the API as they are, with texts for moments: a database of the browser keeps no Moment objects.

export interface OfflineSession {
    scheduleSessionId: number;
    date: string;
    branchId: number;
    branchName?: string;
    startTime: string;
    endTime: string;
    endUtc: string;
    mode: ScheduleMode;
    isToday: boolean;
    freePlaces: number;
}

export interface OfflineAppointment {
    /** Null for one that was booked offline and has not been sent. */
    appointmentId: number | null;
    appointmentStatus: AppointmentStatus;
    source: AppointmentSource;
    type: AppointmentType;
    patientId: number | null;
    patientName: string;
    patientPhone?: string | null;
    serviceName: string;
    scheduleSessionId: number;
    sessionDate: string;
    date: string;
    startTime?: string | null;
    startUtc?: string | null;
    queueNumber?: string | null;
    status?: QueueStatus | null;
    checkInTime?: string | null;
    calledTime?: string | null;
    skippedTime?: string | null;
    isUrgent: boolean;
    urgentReason?: string | null;
    skipCount: number;
    price?: number | null;
    paid?: number | null;
    lastFollowUpDate?: string | null;
}

export interface OfflineService {
    id: number;
    nameAr: string;
    nameEn?: string;
    price: number;
    requirements?: ProcedureRequirementDto | null;
    branchIds: number[];
    scheduleSessionIds: number[];
}

export interface OfflinePlace {
    serviceId: number;
    scheduleSessionId: number;
    sessionDate: string;
    date: string;
    startTime?: string | null;
    startUtc?: string | null;
    blockedUntilUtc?: string | null;
}

export interface OfflineVisitText {
    complaint?: string;
    diagnosis?: string;
    treatment?: string;
    notes?: string;
    recommendations?: string;
    medicines?: Pick<MedicineDto, 'name' | 'instructions'>[];
    recommendedFollowUpDate?: string;
    versionNumber: number;
}

export interface OfflineVisit extends OfflineVisitText {
    appointmentId: number | null;
    /** Of the booking, for a patient who was booked offline. */
    bookingOperationId?: string;
    date: string;
    isVoided?: boolean;
    voidReason?: string;
}

export interface OfflineRecord {
    patientId: number;
    history?: string;
    chronicDiseases?: string;
    allergies?: string;
    currentMedications?: string;
    notes?: string;
    visits: OfflineVisit[];
}

export interface OfflinePackage {
    issuedAt: string;
    today: string;
    lateAfterMinutes: number;
    permissions: string[];
    sessions: OfflineSession[];
    appointments: OfflineAppointment[];
    services?: OfflineService[] | null;
    places?: OfflinePlace[] | null;
    consent?: { version: string; text: string } | null;
}

export interface OfflineBooking {
    branchId: number;
    serviceId: number;
    scheduleSessionId: number;
    sessionDate: string;
    startUtc?: string;
    isWalkIn: boolean;
    fullName: string;
    phoneNumber: string;
    age?: number;
    gender?: Gender;
    hasReferral: boolean;
    consentVersion: string;
    language: string;
}

/** As the server takes it. */
export interface OfflineOperation {
    id: string;
    sequence: number;
    type: OfflineOperationType;
    executedAt: string;
    appointmentId?: number;
    bookingOperationId?: string;
    scheduleSessionId?: number;
    sessionDate?: string;
    queueNumber?: number;
    urgentReason?: string;
    amount?: number;
    booking?: OfflineBooking;
    visit?: OfflineVisitText;
}

/** Encrypted. Bound to the place where it is kept, so that nothing can be put in another one. */
export interface Sealed {
    iv: Uint8Array<ArrayBuffer>;
    data: ArrayBuffer;
}

/** Encrypted for someone whose PIN is not needed to do so. */
export interface Envelope extends Sealed {
    key: ArrayBuffer;
}

export interface DeviceRecord {
    deviceId: string;
    name: string;
    status: DeviceStatus;
    code?: number;
    branchId?: number;
    canBook: boolean;
    signKey: CryptoKey;
    wrapKey: CryptoKey;
    /** How far the clock of the server is ahead, in milliseconds. */
    offset: number;
    /** The latest time that the clock of the computer has shown. It must not go back. */
    lastTime: number;
    /** The day whose data were given back to the server: it is not downloaded again. */
    releasedOn?: string;
}

export interface OfflineUserRecord {
    userId: number;
    name: string;
    /** Gone after too many wrong PINs. */
    pin: (Sealed & { salt: Uint8Array<ArrayBuffer>; innerIv: Uint8Array<ArrayBuffer>; wrong: number }) | null;
    /** The same key, for the recovery key of the server. */
    backup: Sealed;
    publicKey: CryptoKey;
    privateKey: Sealed;
    /** The appointments that offline bookings have become, while there is still work about them. */
    booked: Record<string, number>;
    /** How many operations wait for a decision since the user last looked. */
    refused: number;
}

export interface PackageRecord {
    userId: number;
    issuedAt: number;
    sealed: Envelope;
}

export interface MedicalRow {
    userId: number;
    /** The end of the day it is for. */
    until: number;
    sealed: Envelope;
}

/** Pending: never sent. Sent: perhaps with the server. Done: with the server. Refused: only this device has it. */
export type OperationState = 'pending' | 'sent' | 'done' | 'refused';

export function isUnsent(state: OperationState): boolean {
    return state === 'pending' || state === 'sent';
}

export interface OperationRecord {
    id: string;
    userId: number;
    sequence: number;
    state: OperationState;
    /** Of a done one that was applied. The others wait for a decision on the server. */
    isApplied?: boolean;
    sealed: Sealed;
}

/** What a sealed operation holds. The text is sent as it is, each time the same. */
export interface OperationContent {
    json: string;
    patientName: string;
}

export interface OpenOperation {
    record: OperationRecord;
    operation: OfflineOperation;
    json: string;
    patientName: string;
}
