using Abp.Dependency;
using Abp.Runtime.Security;
using Abp.Timing;
using Microsoft.AspNetCore.Http;
using Nabda.Authentication.JwtBearer;
using Nabda.Authorization.Login;
using Nabda.Authorization.Users;
using Nabda.Models.TokenAuth;
using Nabda.Sessions;
using Nabda.Sessions.Dto;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;

namespace Nabda.Authentication
{
    /// <summary>
    /// Starts and continues a session in the current request: the refresh token goes into a cookie that scripts
    /// cannot read, and the access token into the answer.
    /// </summary>
    public class PortalSessionIssuer : IPortalSessionIssuer, ITransientDependency
    {
        private const string CookiePath = "/api/TokenAuth";
        private static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);

        private readonly TokenAuthConfiguration _configuration;
        private readonly RefreshTokenManager _refreshTokenManager;
        private readonly LoginClaimsFactory _claimsFactory;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public PortalSessionIssuer(
            TokenAuthConfiguration configuration,
            RefreshTokenManager refreshTokenManager,
            LoginClaimsFactory claimsFactory,
            IHttpContextAccessor httpContextAccessor)
        {
            _configuration = configuration;
            _refreshTokenManager = refreshTokenManager;
            _claimsFactory = claimsFactory;
            _httpContextAccessor = httpContextAccessor;
        }

        private HttpContext HttpContext => _httpContextAccessor.HttpContext;

        /// <summary>A portal session that ends with the browser.</summary>
        public async Task<PortalSessionDto> IssueAsync(User user)
        {
            var session = await StartAsync(user, LoginClient.Portal, false, null);

            return new PortalSessionDto
            {
                AccessToken = session.AccessToken,
                EncryptedAccessToken = session.EncryptedAccessToken,
                ExpireInSeconds = session.ExpireInSeconds,
                UserId = session.UserId.Value,
                UserType = session.UserType
            };
        }

        public async Task<LoginResultModel> StartAsync(User user, LoginClient client, bool rememberMe, string deviceName)
        {
            var issued = await _refreshTokenManager.IssueAsync(user, client, rememberMe, deviceName);

            return await CreateAsync(issued, client);
        }

        public async Task<LoginResultModel> CreateAsync(IssuedRefreshToken issued, LoginClient client)
        {
            var claims = await _claimsFactory.CreateAsync(issued.UserId, issued.TenantId);
            var accessToken = CreateAccessToken(CreateJwtClaims(claims), AccessTokenLifetime);

            // Without "remember me" the browser forgets the cookie when it closes.
            var isPersistent = client == LoginClient.Patient || issued.RememberMe;
            HttpContext.Response.Cookies.Append(CookieName(client), issued.Token,
                CreateCookieOptions(isPersistent ? new DateTimeOffset(DateTime.SpecifyKind(issued.ExpiresAt, DateTimeKind.Utc)) : (DateTimeOffset?)null));
            HttpContext.Response.Headers["Cache-Control"] = "no-store";

            return new LoginResultModel
            {
                AccessToken = accessToken,
                EncryptedAccessToken = GetEncryptedAccessToken(accessToken),
                ExpireInSeconds = (int)AccessTokenLifetime.TotalSeconds,
                UserId = issued.UserId,
                UserType = claims.First(c => c.Type == NabdaClaimTypes.UserType).Value
            };
        }

        public void DeleteCookie(LoginClient client)
        {
            HttpContext.Response.Cookies.Delete(CookieName(client), CreateCookieOptions(null));
        }

        public static string CookieName(LoginClient client)
        {
            return client == LoginClient.Patient ? "nabda_rt_patient" : "nabda_rt_portal";
        }

        public string CreateAccessToken(IEnumerable<Claim> claims, TimeSpan? expiration = null)
        {
            var now = Clock.Now;

            var jwtSecurityToken = new JwtSecurityToken(
                issuer: _configuration.Issuer,
                audience: _configuration.Audience,
                claims: claims,
                notBefore: now,
                expires: now.Add(expiration ?? _configuration.Expiration),
                signingCredentials: _configuration.SigningCredentials
            );

            return new JwtSecurityTokenHandler().WriteToken(jwtSecurityToken);
        }

        public static List<Claim> CreateJwtClaims(IEnumerable<Claim> identityClaims)
        {
            var claims = identityClaims.ToList();
            var nameIdClaim = claims.First(c => c.Type == ClaimTypes.NameIdentifier);

            // Specifically add the jti (random nonce), iat (issued timestamp), and sub (subject/user) claims.
            claims.AddRange(new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, nameIdClaim.Value),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Iat, new DateTimeOffset(Clock.Now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
            });

            return claims;
        }

        public static string GetEncryptedAccessToken(string accessToken)
        {
            return SimpleStringCipher.Instance.Encrypt(accessToken);
        }

        private CookieOptions CreateCookieOptions(DateTimeOffset? expires)
        {
            return new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Strict,
                Path = HttpContext.Request.PathBase + CookiePath,
                IsEssential = true,
                Expires = expires
            };
        }
    }
}
