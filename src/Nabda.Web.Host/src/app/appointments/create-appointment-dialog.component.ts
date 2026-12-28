import {
    ChangeDetectionStrategy,
    Component,
    computed,
    EventEmitter,
    inject,
    Injector,
    OnInit,
    Signal,
    signal,
    viewChild,
} from '@angular/core';
import { BsModalRef } from 'ngx-bootstrap/modal';
import { forkJoin, of } from 'rxjs';
import { switchMap } from 'rxjs/operators';
import { AppComponentBase } from '@shared/app-component-base';
import { AbpModalFooterComponent } from '@shared/components/modal/abp-modal-footer.component';
import { AbpModalHeaderComponent } from '@shared/components/modal/abp-modal-header.component';
import { injectDialogLoad } from '@shared/components/loader/dialog-load';
import { PulseLoaderComponent } from '@shared/components/loader/pulse-loader.component';
import { FORM_IMPORTS } from '@shared/forms/form-imports';
import { isAnswerLost, RequestKey } from '@shared/helpers/request-key';
import { LocalizePipe } from '@shared/pipes/localize.pipe';
import {
    AppointmentServiceProxy,
    BranchDto,
    BranchServiceProxy,
    CreateAppointmentDto,
    Gender,
    ICreateAppointmentDto,
    Int64EntityDto,
    PatientConsentDto,
    QueueServiceProxy,
    ServiceDto,
    ServiceServiceProxy,
    SlotDto,
} from '@shared/service-proxies/service-proxies';
import { ProcedureRequirementsComponent } from './procedure-requirements.component';
import { SlotPickerComponent } from './slot-picker.component';

export interface WalkInSession {
    scheduleSessionId: number;
    date: string;
    branchId: number;
    branchName?: string;
}

/** Books for a patient: at a free time, or for someone who is already here. */
@Component({
    templateUrl: './create-appointment-dialog.component.html',
    changeDetection: ChangeDetectionStrategy.OnPush,
    standalone: true,
    imports: [
        ...FORM_IMPORTS,
        AbpModalHeaderComponent,
        AbpModalFooterComponent,
        LocalizePipe,
        ProcedureRequirementsComponent,
        PulseLoaderComponent,
        SlotPickerComponent,
    ],
})
export class CreateAppointmentDialogComponent extends AppComponentBase implements OnInit {
    /** The session of someone who is here without an appointment. */
    walkIn: WalkInSession | null = null;
    onSave = new EventEmitter<void>();

    readonly bsModalRef = inject(BsModalRef);
    readonly loading = signal(true);
    readonly saving = signal(false);
    readonly branches = signal<BranchDto[]>([]);
    readonly services = signal<ServiceDto[]>([]);
    readonly branchId = signal<number>(undefined);
    readonly serviceId = signal<number>(undefined);
    readonly slot = signal<SlotDto | null>(null);
    readonly slotMissing = signal(false);
    readonly requirements = computed(
        () => this.services().find((service) => service.id === this.serviceId())?.requirements
    );
    readonly asksAge = computed(() => this.requirements()?.minAge != null || this.requirements()?.maxAge != null);
    /** The times to choose from, if the server cannot be asked. */
    readonly offered: Signal<SlotDto[] | null> = signal(null);
    readonly Gender = Gender;
    readonly genders = [Gender.Male, Gender.Female];
    readonly isArabic = abp.localization.currentLanguage.name === 'ar';

    fullName = '';
    phoneNumber = '';
    language = 'ar';
    age: number | null = null;
    gender: Gender | null = null;
    hasReferral = false;
    agreed = false;
    consent: PatientConsentDto;

    protected allServices: ServiceDto[] = [];

    private readonly key = new RequestKey();
    private readonly load = injectDialogLoad();
    private readonly picker = viewChild(SlotPickerComponent);
    private readonly appointments = inject(AppointmentServiceProxy);
    private readonly queue = inject(QueueServiceProxy);
    private readonly branchService = inject(BranchServiceProxy);
    private readonly serviceService = inject(ServiceServiceProxy);

    constructor(injector: Injector) {
        super(injector);
    }

    ngOnInit(): void {
        this.load(
            forkJoin([
                this.branchService.getAll(100, 0),
                this.serviceService.getAll(100, 0),
                this.appointments.getConsent(),
            ]),
            ([branches, services, consent]) =>
                this.show(
                    branches.items.filter((branch) => branch.isActive),
                    services.items.filter((service) => service.isActive),
                    consent
                )
        );
    }

    setBranch(id: number): void {
        this.branchId.set(id);
        this.services.set(this.allServices.filter((service) => service.branchIds.includes(id)));
        if (!this.services().some((service) => service.id === this.serviceId())) {
            this.serviceId.set(this.services().length === 1 ? this.services()[0].id : undefined);
        }
    }

    save(): void {
        const slot = this.slot();
        this.slotMissing.set(!this.walkIn && !slot);
        if (this.slotMissing()) {
            return;
        }

        this.saving.set(true);
        this.book({
            branchId: this.branchId(),
            serviceId: this.serviceId(),
            scheduleSessionId: this.walkIn?.scheduleSessionId ?? slot.scheduleSessionId,
            sessionDate: this.walkIn?.date ?? slot.sessionDate,
            startUtc: slot?.startUtc,
            isWalkIn: !!this.walkIn,
            fullName: this.fullName,
            phoneNumber: this.phoneNumber,
            age: this.asksAge() ? this.age : undefined,
            gender: this.requirements()?.gender ? this.gender : undefined,
            hasReferral: !!this.requirements()?.referralRequired && this.hasReferral,
            consentVersion: this.consent.version,
            language: this.language,
        });
    }

    protected show(branches: BranchDto[], services: ServiceDto[], consent: PatientConsentDto): void {
        this.branches.set(branches);
        this.allServices = services;
        this.consent = consent;
        this.setBranch(this.walkIn?.branchId ?? (branches.length === 1 ? branches[0].id : undefined));
        this.loading.set(false);
    }

    protected book(content: Omit<ICreateAppointmentDto, 'key'>): void {
        this.appointments.create(new CreateAppointmentDto({ ...content, key: this.key.for(content) })).subscribe({
            next: (appointment) => this.finish(appointment.id),
            error: (error) => {
                this.saving.set(false);
                // Someone else may have taken the time. After a lost answer it may be this booking that took it, so the
                // choice stays, and trying again cannot book twice
                if (!isAnswerLost(error)) {
                    this.picker()?.reload();
                }
            },
        });
    }

    /** Someone who is here joins the queue at once. */
    private finish(id: number): void {
        const joins = this.walkIn && this.isGranted('Clinic.Queue');
        of(null)
            .pipe(switchMap(() => (joins ? this.queue.checkIn(new Int64EntityDto({ id })) : of(null))))
            .subscribe({
                next: () => this.close(true),
                // The appointment is there. The list shows it, and the queue can be joined from it
                error: () => this.close(false),
            });
    }

    private close(isDone: boolean): void {
        if (isDone) {
            this.notify.success(this.l(this.walkIn ? 'PatientAdded' : 'AppointmentBooked'));
        }
        this.bsModalRef.hide();
        this.onSave.emit();
    }
}
