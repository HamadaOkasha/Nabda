using Abp.Domain.Repositories;
using Abp.Domain.Uow;
using Abp.EntityFrameworkCore;
using Abp.Localization;
using Abp.Runtime.Session;
using Microsoft.EntityFrameworkCore;
using Nabda.Authorization.Users;
using Nabda.Bookings;
using Nabda.Branches;
using Nabda.Doctors;
using Nabda.EntityFrameworkCore;
using Nabda.Geography;
using Nabda.Locking;
using Nabda.MultiTenancy;
using Nabda.Patients;
using Nabda.Scheduling;
using Nabda.Services;
using Nabda.Specialties;
using Nabda.Timing;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Nabda.SqlTests;

/// <summary>
/// Clinics to book in, and the smallest booking there can be: save through a manager, which looks for an overlap.
/// </summary>
public abstract class BookingSqlTestBase : NabdaSqlTestBase
{
    protected static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    /// <summary>A Monday far enough ahead.</summary>
    protected static readonly DateOnly Monday = new(2030, 1, 7);

    protected static readonly DateOnly Tuesday = Monday.AddDays(1);

    protected BookingSqlTestBase(SqlTestFixture fixture)
        : base(fixture)
    {
    }

    protected record Clinic(int TenantId, int DoctorId, int BranchId, int ServiceId, int SessionId, long PatientId = 0);

    /// <summary>A time asked for, of 30 minutes.</summary>
    protected record Wish(DateOnly SessionDate, DateTime? StartUtc, string Phone = "+201001234567")
    {
        public DateTime? BlockedUntilUtc => StartUtc?.AddMinutes(30);

        public IReadOnlyList<DateOnly> Dates => BookingDates.For(SessionDate, StartUtc, BlockedUntilUtc);
    }

    protected static Wish At(DateOnly sessionDate, int hour, int minute = 0, DateOnly? calendarDate = null)
    {
        var local = (calendarDate ?? sessionDate).ToDateTime(new TimeOnly(hour, minute));

        return new Wish(sessionDate, EgyptTime.ToUtc(local));
    }

    protected IDisposable ActFor(Clinic clinic)
    {
        return Resolve<IAbpSession>().Use(clinic.TenantId, null);
    }

    /// <summary>The booking transaction of the application, with the parts a test replaces.</summary>
    protected BookingTransaction Transaction(bool gate = true, IAppLock appLock = null)
    {
        return IocManager.IocContainer.Resolve<BookingTransaction>(new Castle.MicroKernel.Arguments()
            .AddNamed("gate", gate ? Resolve<IBookingGate>() : new NoGate())
            .AddNamed("appLock", appLock ?? Resolve<IAppLock>()));
    }

    /// <summary>The save, to run inside the booking transaction.</summary>
    protected async Task<string> SaveAsync(Clinic clinic, Wish wish, BookingContext context, bool asHold = false)
    {
        if (asHold)
        {
            var hold = NewHold(clinic, wish);
            await Resolve<AppointmentHoldManager>().CreateAsync(context, hold);

            return hold.PublicId.ToString();
        }

        return await SaveAppointmentAsync(clinic, wish, context);
    }

    /// <summary>A quick check, as a caller of the booking transaction would make it.</summary>
    protected async Task<bool> IsTakenAsync(Wish wish, DateTime now)
    {
        var (start, end) = (wish.StartUtc, wish.BlockedUntilUtc);

        return await (await Resolve<IRepository<Appointment, long>>().GetAllAsync()).AsNoTracking()
                   .Where(Appointment.TakesTime)
                   .AnyAsync(a => a.StartUtc < end && start < a.BlockedUntilUtc) ||
               await (await Resolve<IRepository<AppointmentHold, long>>().GetAllAsync()).AsNoTracking()
                   .Where(AppointmentHold.LiveAt(now))
                   .AnyAsync(h => h.StartUtc < end && start < h.BlockedUntilUtc);
    }

    protected async Task<string> SaveAppointmentAsync(Clinic clinic, Wish wish, BookingContext context)
    {
        var appointment = NewAppointment(clinic, wish);
        await Resolve<AppointmentManager>().CreateAsync(context, appointment, AppointmentActor.Patient);

        return appointment.Number;
    }

    /// <summary>A row as it is, past the managers and the booking transaction, in any status.</summary>
    protected Task<string> AddRowAsync(Clinic clinic, Wish wish, Action<Appointment> change = null)
    {
        return InClinicAsync(clinic, context =>
        {
            var appointment = NewAppointment(clinic, wish);
            appointment.Number = Guid.NewGuid().ToString("N")[..Appointment.NumberLength];
            change?.Invoke(appointment);
            context.Add(appointment);

            return Task.FromResult(appointment.Number);
        });
    }

    protected static AppointmentHold NewHold(Clinic clinic, Wish wish)
    {
        var hold = new AppointmentHold { Phone = wish.Phone };
        Fill(hold, clinic, wish);

        return hold;
    }

    protected static Appointment NewAppointment(Clinic clinic, Wish wish)
    {
        var appointment = new Appointment
        {
            TenantPatientId = clinic.PatientId,
            Status = AppointmentStatus.Confirmed,
            Source = AppointmentSource.Online,
            ServiceName = "Consultation",
            DurationMinutes = 30
        };
        Fill(appointment, clinic, wish);

        return appointment;
    }

    private static void Fill(BookedSlot slot, Clinic clinic, Wish wish)
    {
        var local = wish.StartUtc == null ? (DateTime?)null : EgyptTime.ToLocal(wish.StartUtc.Value);

        slot.TenantId = clinic.TenantId;
        slot.DoctorId = clinic.DoctorId;
        slot.BranchId = clinic.BranchId;
        slot.ServiceId = clinic.ServiceId;
        slot.ScheduleSessionId = clinic.SessionId;
        slot.SessionDate = wish.SessionDate;
        slot.LocalDate = local == null ? wish.SessionDate : DateOnly.FromDateTime(local.Value);
        slot.StartTime = local == null ? null : TimeOnly.FromDateTime(local.Value);
        slot.EndTime = local == null ? null : TimeOnly.FromDateTime(local.Value.AddMinutes(30));
        slot.StartUtc = wish.StartUtc;
        slot.EndUtc = wish.BlockedUntilUtc;
        slot.BlockedUntilUtc = wish.BlockedUntilUtc;
    }

    protected Task<NabdaDbContext> ContextAsync()
    {
        return Resolve<IDbContextProvider<NabdaDbContext>>().GetDbContextAsync();
    }

    /// <summary>Runs as the clinic in its own transaction, and saves.</summary>
    protected async Task<T> InClinicAsync<T>(Clinic clinic, Func<NabdaDbContext, Task<T>> work)
    {
        using var session = ActFor(clinic);

        return await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var result = await work(context);
            await context.SaveChangesAsync();

            return result;
        });
    }

    protected Task<int> CountAsync<T>(Clinic clinic)
        where T : class
    {
        return InClinicAsync(clinic, context => context.Set<T>().CountAsync());
    }

    /// <summary>A paid doctor with a branch, a service and a session.</summary>
    protected async Task<Clinic> CreateClinicAsync()
    {
        var name = "b" + Guid.NewGuid().ToString("N");
        // Refusals are localized, and the test database is not seeded
        await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            if (!await context.Languages.AnyAsync(l => l.TenantId == null))
            {
                context.Languages.Add(new ApplicationLanguage(null, "en", "English"));
                context.Languages.Add(new ApplicationLanguage(null, "ar", "Arabic"));
                await context.SaveChangesAsync();
            }
        });
        var tenantId = await InUnitOfWorkAsync(() =>
            Resolve<IRepository<Tenant>>().InsertAndGetIdAsync(new Tenant(name, name)));

        var (doctorId, geoUnitId) = await InUnitOfWorkAsync(async () =>
        {
            var context = await ContextAsync();
            var user = new User
            {
                UserName = name, NormalizedUserName = name.ToUpperInvariant(), Name = "Test", Surname = "Doctor",
                EmailAddress = name + "@test.invalid", NormalizedEmailAddress = (name + "@TEST.INVALID").ToUpperInvariant(),
                Password = "not-used"
            };
            var specialty = new Specialty { NameAr = name, NameEn = name, NormalizedName = name };
            var geoUnit = new GeoUnit { Level = GeoLevel.Markaz, NameAr = name, NameEn = name, NormalizedName = name };
            context.AddRange(user, specialty, geoUnit);
            await context.SaveChangesAsync();

            var doctor = new Doctor
            {
                UserId = user.Id, TenantId = tenantId, Slug = name, FullName = name, NormalizedName = name,
                SpecialtyId = specialty.Id
            };
            context.Add(doctor);
            await context.SaveChangesAsync();

            return (doctor.Id, geoUnit.Id);
        });

        var clinic = new Clinic(tenantId, doctorId, 0, 0, 0);

        return await InClinicAsync(clinic, async context =>
        {
            var branch = new Branch
            {
                TenantId = tenantId, OwnerDoctorId = doctorId, Name = "Branch", Address = "Street", GeoUnitId = geoUnitId
            };
            var service = new Service
            {
                TenantId = tenantId, OwnerDoctorId = doctorId, NameAr = "كشف", Type = ServiceType.Consultation,
                Price = 100, DurationMinutes = 30
            };
            context.AddRange(branch, service);
            await context.SaveChangesAsync();

            var session = new ScheduleSession
            {
                TenantId = tenantId, OwnerDoctorId = doctorId, BranchId = branch.Id, DayOfWeek = DayOfWeek.Monday,
                StartTime = new TimeOnly(10, 0), EndTime = new TimeOnly(14, 0), SlotMinutes = 15,
                ValidFrom = new DateOnly(2026, 1, 1)
            };
            var patient = new Patient { FullName = "Mona", NormalizedName = "mona", Phone = "+201001234567" };
            context.AddRange(session, patient);
            await context.SaveChangesAsync();
            var tenantPatient = new TenantPatient { TenantId = tenantId, PatientId = patient.Id, PatientNumber = 1, FullName = "Mona", NormalizedName = "mona" };
            context.Add(tenantPatient);
            await context.SaveChangesAsync();

            return clinic with { BranchId = branch.Id, ServiceId = service.Id, SessionId = session.Id, PatientId = tenantPatient.Id };
        });
    }

    /// <summary>Lets <paramref name="parties"/> callers pass only once all of them have arrived.</summary>
    protected class Rendezvous
    {
        private readonly TaskCompletionSource _all = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _missing;

        public Rendezvous(int parties)
        {
            _missing = parties;
        }

        public Task ArriveAsync()
        {
            if (System.Threading.Interlocked.Decrement(ref _missing) == 0)
            {
                _all.SetResult();
            }

            return _all.Task.WaitAsync(Deadline);
        }
    }

    protected class NoGate : IBookingGate, IDisposable
    {
        public Task<IDisposable> EnterAsync(int doctorId, IReadOnlyList<DateOnly> orderedDates)
        {
            return Task.FromResult<IDisposable>(this);
        }

        public void Dispose()
        {
        }
    }
}
