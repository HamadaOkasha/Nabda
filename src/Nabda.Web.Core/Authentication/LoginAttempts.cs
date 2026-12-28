using Abp.Dependency;
using Abp.Domain.Uow;
using Nabda.Authorization.Login;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Nabda.Authentication
{
    /// <summary>What every check of a password does around it, for the API and for the pages of patients.</summary>
    public class LoginAttempts : ITransientDependency
    {
        private readonly LoginOptions _options;
        private readonly PasswordLoginManager _passwords;

        public LoginAttempts(LoginOptions options, PasswordLoginManager passwords)
        {
            _options = options;
            _passwords = passwords;
        }

        /// <returns>The one account, or null after the delay.</returns>
        public async Task<LoginAccount> VerifyPatientAsync(string phone, string password, LoginDevice device)
        {
            var started = Stopwatch.StartNew();
            var accounts = await VerifyAsync(() => _passwords.VerifyPatientAsync(phone, password, device));
            if (accounts.Count == 1)
            {
                return accounts[0];
            }

            await DelayFailureAsync(started);

            return null;
        }

        /// <summary>
        /// When something else changes an account during the check, it starts again, and after a few times
        /// counts as failed like any other.
        /// </summary>
        public async Task<List<LoginAccount>> VerifyAsync(Func<Task<List<LoginAccount>>> verify)
        {
            for (var attempt = 1; attempt <= 3; attempt++)
            {
                try
                {
                    return await verify();
                }
                catch (AbpDbConcurrencyException)
                {
                    // Rolled back
                }
            }

            return new List<LoginAccount>();
        }

        /// <summary>
        /// A failure is answered on a fixed boundary, so that its timing says nothing: not even how many accounts a
        /// phone number has.
        /// </summary>
        public Task DelayFailureAsync(Stopwatch started)
        {
            var step = (long)_options.FailureDelay.TotalMilliseconds;

            return Task.Delay((int)(step - started.ElapsedMilliseconds % step));
        }
    }
}
