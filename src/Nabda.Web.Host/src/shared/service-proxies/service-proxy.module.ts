import { NgModule } from '@angular/core';
import { HTTP_INTERCEPTORS } from '@angular/common/http';
import { AbpHttpConfigurationService, AbpHttpInterceptor } from 'abp-ng2-module';

import * as ApiServiceProxies from './service-proxies';
import { NabdaHttpConfigurationService } from './nabda-http-configuration.service';
import { AuthInterceptor } from '@shared/auth/auth.interceptor';

@NgModule({
    providers: [
        ApiServiceProxies.AppointmentServiceProxy,
        ApiServiceProxies.AvailabilityServiceProxy,
        ApiServiceProxies.BranchServiceProxy,
        ApiServiceProxies.ClinicActivationServiceProxy,
        ApiServiceProxies.ClinicSettingsServiceProxy,
        ApiServiceProxies.ConfigurationServiceProxy,
        ApiServiceProxies.DashboardServiceProxy,
        ApiServiceProxies.DoctorApplicationServiceProxy,
        ApiServiceProxies.DoctorPageServiceProxy,
        ApiServiceProxies.DoctorPaymentServiceProxy,
        ApiServiceProxies.DoctorRegistrationServiceProxy,
        ApiServiceProxies.DoctorReviewServiceProxy,
        ApiServiceProxies.DoctorUploadServiceProxy,
        ApiServiceProxies.ApiServiceProxy,
        ApiServiceProxies.GeoUnitServiceProxy,
        ApiServiceProxies.PageReportServiceProxy,
        ApiServiceProxies.PasswordResetServiceProxy,
        ApiServiceProxies.PatientServiceProxy,
        ApiServiceProxies.PaymentRequestServiceProxy,
        ApiServiceProxies.PaymentAccountServiceProxy,
        ApiServiceProxies.AppointmentPaymentServiceProxy,
        ApiServiceProxies.FollowUpServiceProxy,
        ApiServiceProxies.MedicalAttachmentServiceProxy,
        ApiServiceProxies.MedicalRecordServiceProxy,
        ApiServiceProxies.MedicalUploadServiceProxy,
        ApiServiceProxies.MedicalVisitServiceProxy,
        ApiServiceProxies.PlanServiceProxy,
        ApiServiceProxies.PlatformDashboardServiceProxy,
        ApiServiceProxies.ProfileServiceProxy,
        ApiServiceProxies.QueueServiceProxy,
        ApiServiceProxies.ReportServiceProxy,
        ApiServiceProxies.RoleServiceProxy,
        ApiServiceProxies.ScheduleExceptionServiceProxy,
        ApiServiceProxies.ScheduleSessionServiceProxy,
        ApiServiceProxies.ServiceServiceProxy,
        ApiServiceProxies.SessionServiceProxy,
        ApiServiceProxies.SpecialtyServiceProxy,
        ApiServiceProxies.StaffServiceProxy,
        ApiServiceProxies.SubscriptionServiceProxy,
        ApiServiceProxies.AuditLogServiceProxy,
        ApiServiceProxies.MessageTextServiceProxy,
        ApiServiceProxies.PlatformSettingsServiceProxy,
        ApiServiceProxies.PrivacyServiceProxy,
        ApiServiceProxies.RevenueReportServiceProxy,
        ApiServiceProxies.SystemStatusServiceProxy,
        ApiServiceProxies.TenantServiceProxy,
        ApiServiceProxies.TokenAuthServiceProxy,
        ApiServiceProxies.UserServiceProxy,
        { provide: AbpHttpConfigurationService, useClass: NabdaHttpConfigurationService },
        { provide: HTTP_INTERCEPTORS, useClass: AbpHttpInterceptor, multi: true },
        { provide: HTTP_INTERCEPTORS, useClass: AuthInterceptor, multi: true },
    ],
})
export class ServiceProxyModule {}
