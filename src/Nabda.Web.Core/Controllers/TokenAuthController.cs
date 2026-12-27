using Abp.Auditing;
using Abp.Authorization;
using Abp.Authorization.Users;
using Abp.Configuration.Startup;
using Abp.Domain.Uow;
using Abp.MultiTenancy;
using Abp.Timing;
using Abp.UI;
using Nabda.Authentication;
using Nabda.Authentication.JwtBearer;
using Nabda.Authorization;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Models.TokenAuth;
using Nabda.MultiTenancy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;

namespace Nabda.Controllers
{
    /// <summary>
    /// Signs people in. The tenant comes from the account, never from the request. Refresh tokens travel only
    /// in cookies that scripts cannot read. Nothing here is audited, so passwords, phone numbers and tickets
    /// stay out of the audit log.
    /// </summary>
    [Route("api/[controller]/[action]")]
    [DisableAuditing]
    [AllowAnonymous] // Signing in, and acting on the refresh cookie, happen without an access token
    [IgnoreAntiforgeryToken] // JSON bodies, and RefreshHeader where a cookie acts, already stop cross-site requests
    public class TokenAuthController : NabdaControllerBase
    {
        private const string CookiePath = "/api/TokenAuth";

        /// <summary>Must be sent with Refresh and Logout. Another site cannot add it without our CORS policy.</summary>
        public const string RefreshHeader = "X-Nabda-Refresh";

        private readonly LogInManager _logInManager;
        private readonly ITenantCache _tenantCache;
        private readonly AbpLoginResultTypeHelper _abpLoginResultTypeHelper;
        private readonly TokenAuthConfiguration _configuration;
        private readonly IMultiTenancyConfig _multiTenancyConfig;
        private readonly PasswordLoginManager _passwordLoginManager;
        private readonly LoginTicketManager _ticketManager;
        private readonly RefreshTokenManager _refreshTokenManager;
        private readonly PortalSessionIssuer _sessions;
        private readonly LoginOptions _loginOptions;

        public TokenAuthController(
            LogInManager logInManager,
            ITenantCache tenantCache,
            AbpLoginResultTypeHelper abpLoginResultTypeHelper,
            TokenAuthConfiguration configuration,
            IMultiTenancyConfig multiTenancyConfig,
            PasswordLoginManager passwordLoginManager,
            LoginTicketManager ticketManager,
            RefreshTokenManager refreshTokenManager,
            PortalSessionIssuer sessions,
            LoginOptions loginOptions)
        {
            _logInManager = logInManager;
            _tenantCache = tenantCache;
            _abpLoginResultTypeHelper = abpLoginResultTypeHelper;
            _configuration = configuration;
            _multiTenancyConfig = multiTenancyConfig;
            _passwordLoginManager = passwordLoginManager;
            _ticketManager = ticketManager;
            _refreshTokenManager = refreshTokenManager;
            _sessions = sessions;
            _loginOptions = loginOptions;
        }

        // Each step below commits on its own. One transaction around the action would undo the failure
        // counts and revocations when the request then fails.

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<LoginResultModel> PortalLogin([FromBody] PortalLoginModel model)
        {
            var started = Stopwatch.StartNew();
            var device = ReadDevice(LoginClient.Portal);
            var accounts = await VerifyAsync(
                () => _passwordLoginManager.VerifyPortalAsync(model.Login, model.Password, device));
            if (accounts.Count == 0)
            {
                throw await LoginFailedAsync(started);
            }

            RememberDevice(LoginClient.Portal, device);

            if (accounts.Count == 1)
            {
                return await _sessions.StartAsync(accounts[0].User, LoginClient.Portal, model.RememberMe, model.DeviceName);
            }

            var users = accounts.Select(a => a.User).ToList();

            return new LoginResultModel
            {
                RequiresClinicChoice = true,
                Ticket = await _ticketManager.CreateAsync(users, model.RememberMe, model.DeviceName),
                Clinics = accounts
                    .Select(a => new ClinicChoiceModel { AccountId = a.User.Id, ClinicName = a.ClinicName })
                    .ToList()
            };
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<LoginResultModel> SelectClinic([FromBody] SelectClinicModel model)
        {
            var started = Stopwatch.StartNew();
            var choice = await _ticketManager.ConsumeAsync(model.Ticket, model.AccountId);
            if (!choice.Succeeded)
            {
                throw await LoginFailedAsync(started);
            }

            return await _sessions.StartAsync(choice.User, LoginClient.Portal, choice.RememberMe, choice.DeviceName);
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<LoginResultModel> PatientLogin([FromBody] PatientLoginModel model)
        {
            var started = Stopwatch.StartNew();
            var device = ReadDevice(LoginClient.Patient);
            var accounts = await VerifyAsync(
                () => _passwordLoginManager.VerifyPatientAsync(model.Phone, model.Password, device));
            if (accounts.Count != 1)
            {
                throw await LoginFailedAsync(started);
            }

            RememberDevice(LoginClient.Patient, device);

            return await _sessions.StartAsync(accounts[0].User, LoginClient.Patient, model.RememberMe, model.DeviceName);
        }

        /// <summary>
        /// Trades the refresh cookie for a new one and an access token. 409 means another request of the same
        /// browser has just done it: send the request again, and it carries the new cookie.
        /// </summary>
        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<ActionResult<LoginResultModel>> Refresh([FromBody] SessionModel model)
        {
            if (!Request.Headers.ContainsKey(RefreshHeader))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!TryGetClient(model.Client, out var client))
            {
                return Unauthorized();
            }

            if (!IsFromAllowedOrigin(client))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (!Request.Cookies.TryGetValue(PortalSessionIssuer.CookieName(client), out var token))
            {
                return Unauthorized();
            }

            var result = await _refreshTokenManager.RotateAsync(token, client);

            // The cookie is left alone on failure: a late answer must not remove the newer one of another tab.
            switch (result.Status)
            {
                case RefreshStatus.Success:
                    return await _sessions.CreateAsync(result.Token, client);
                case RefreshStatus.Retry:
                    return StatusCode(StatusCodes.Status409Conflict);
                default:
                    return Unauthorized();
            }
        }

        [HttpPost]
        [UnitOfWork(IsDisabled = true)]
        public async Task<IActionResult> Logout([FromBody] SessionModel model)
        {
            if (!Request.Headers.ContainsKey(RefreshHeader))
            {
                return StatusCode(StatusCodes.Status403Forbidden);
            }

            if (TryGetClient(model.Client, out var client))
            {
                if (!IsFromAllowedOrigin(client))
                {
                    return StatusCode(StatusCodes.Status403Forbidden);
                }

                if (Request.Cookies.TryGetValue(PortalSessionIssuer.CookieName(client), out var token))
                {
                    await _refreshTokenManager.RevokeFamilyAsync(token, client);
                }

                _sessions.DeleteCookie(client);
            }

            return NoContent();
        }

        [HttpPost]
        public async Task<AuthenticateResultModel> Authenticate([FromBody] AuthenticateModel model)
        {
            var loginResult = await GetLoginResultAsync(
                model.UserNameOrEmailAddress,
                model.Password,
                GetTenancyNameOrNull()
            );

            var accessToken = CreateAccessToken(CreateJwtClaims(loginResult.Identity.Claims));

            return new AuthenticateResultModel
            {
                AccessToken = accessToken,
                EncryptedAccessToken = GetEncryptedAccessToken(accessToken),
                ExpireInSeconds = (int)_configuration.Expiration.TotalSeconds,
                UserId = loginResult.User.Id
            };
        }

        // TEMPORARY until the client uses the logins above; then remove it together with this method. Tenant resolvers are off (NabdaWebCoreModule), so the tenant the
        // client picked is read from its header here, for Authenticate only.
        private string GetTenancyNameOrNull()
        {
            if (!int.TryParse(Request.Headers[_multiTenancyConfig.TenantIdResolveKey], out var tenantId))
            {
                return null;
            }

            return _tenantCache.GetOrNull(tenantId)?.TenancyName;
        }

        private async Task<AbpLoginResult<Tenant, User>> GetLoginResultAsync(string usernameOrEmailAddress, string password, string tenancyName)
        {
            var loginResult = await _logInManager.LoginAsync(usernameOrEmailAddress, password, tenancyName);

            switch (loginResult.Result)
            {
                case AbpLoginResultType.Success:
                    return loginResult;
                default:
                    throw _abpLoginResultTypeHelper.CreateExceptionForFailedLoginAttempt(loginResult.Result, usernameOrEmailAddress, tenancyName);
            }
        }

        private LoginDevice ReadDevice(LoginClient client)
        {
            return new LoginDevice(Request.Cookies[DeviceCookieName(client)]);
        }

        /// <summary>Kept when signing out: it is what tells the owner's browser from a stranger's.</summary>
        private void RememberDevice(LoginClient client, LoginDevice device)
        {
            Response.Cookies.Append(DeviceCookieName(client), device.Issued,
                CreateCookieOptions(new DateTimeOffset(Clock.Now, TimeSpan.Zero).Add(KnownDeviceManager.Lifetime)));
        }

        private static string DeviceCookieName(LoginClient client)
        {
            return client == LoginClient.Patient ? "nabda_dev_patient" : "nabda_dev_portal";
        }

        private CookieOptions CreateCookieOptions(DateTimeOffset? expires)
        {
            return new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = Request.PathBase + CookiePath,
                IsEssential = true,
                Expires = expires
            };
        }

        private static bool TryGetClient(string value, out LoginClient client)
        {
            client = string.Equals(value, "patient", StringComparison.OrdinalIgnoreCase)
                ? LoginClient.Patient
                : LoginClient.Portal;

            return client == LoginClient.Patient || string.Equals(value, "portal", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The old login counts failures without the new one's lock. When it changes an account in between,
        /// the check starts again, and after a few times counts as failed like any other.
        /// </summary>
        private static async Task<List<LoginAccount>> VerifyAsync(Func<Task<List<LoginAccount>>> verify)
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

        private bool IsFromAllowedOrigin(LoginClient client)
        {
            return _loginOptions.Allows(client, Request.Headers["Origin"].ToString());
        }

        /// <summary>
        /// The one answer to every failed login, sent on a fixed boundary so that its timing says nothing either:
        /// not even how many accounts a phone number has.
        /// </summary>
        private async Task<UserFriendlyException> LoginFailedAsync(Stopwatch started)
        {
            var step = (long)_loginOptions.FailureDelay.TotalMilliseconds;
            await Task.Delay((int)(step - started.ElapsedMilliseconds % step));

            return new UserFriendlyException(L("LoginFailedOrLocked"));
        }

        // For Authenticate only
        private string CreateAccessToken(IEnumerable<Claim> claims) => _sessions.CreateAccessToken(claims);

        private static List<Claim> CreateJwtClaims(IEnumerable<Claim> identityClaims) => PortalSessionIssuer.CreateJwtClaims(identityClaims);

        private static string GetEncryptedAccessToken(string accessToken) => PortalSessionIssuer.GetEncryptedAccessToken(accessToken);
    }
}
