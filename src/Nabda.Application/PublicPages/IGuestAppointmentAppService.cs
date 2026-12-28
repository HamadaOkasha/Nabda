using Abp.Application.Services;
using Nabda.PublicPages.Dto;
using System;
using System.Threading.Tasks;

namespace Nabda.PublicPages;

/// <summary>
/// What a patient without an account can do with their appointment. The number and the phone name it together, and the
/// caller lets nobody past <see cref="VerifyAsync"/> without the code. A refusal is a
/// <see cref="Abp.UI.UserFriendlyException"/> with a text for the patient.
/// </summary>
public interface IGuestAppointmentAppService : IApplicationService
{
    /// <summary>Sends a code to the phone, if the appointment is of this phone.</summary>
    /// <param name="formKey">As in <see cref="IPatientAccountAppService.SendCodeAsync"/>.</param>
    Task<GuestCodeDto> SendCodeAsync(string number, string phone, Guid formKey, bool again = false);

    Task<GuestCodeDto> SendBySmsAsync(Guid reference, string phone);

    /// <returns>False if the code is wrong or too old. It works once.</returns>
    Task<bool> VerifyAsync(Guid reference, string phone, string code);

    /// <returns>Null if there is no such appointment.</returns>
    Task<GuestAppointmentDto> FindAsync(string number, string phone);

    /// <summary>Another receipt, while <see cref="GuestAppointmentDto.PaymentAccounts"/> says that one is awaited.</summary>
    Task SendReceiptAsync(string number, string phone, GuestReceiptDto receipt);

    Task CancelAsync(string number, string phone);

    /// <returns>Null if the appointment cannot be moved.</returns>
    Task<PublicTimesDto> GetNewTimesAsync(string number, string phone, DateOnly? from);

    /// <param name="key">Made with the page: the same button pressed twice moves it once.</param>
    Task MoveAsync(string number, string phone, Guid key, string slot);
}
