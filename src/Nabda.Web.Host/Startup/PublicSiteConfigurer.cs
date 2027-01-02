using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nabda.Configuration;
using Nabda.PublicPages;
using Nabda.Web.Host.Pages;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace Nabda.Web.Host.Startup
{
    /// <summary>
    /// The public site: the Razor pages in Pages/ and the files in wwwroot/public. Its requests take a pipeline
    /// of their own, which never signs anyone in, so nothing here applies to the portal or the API.
    /// </summary>
    public static class PublicSiteConfigurer
    {
        // Nothing is allowed that the site does not use. There is no script source, so no script runs.
        private const string ContentSecurityPolicy =
            "default-src 'none'; style-src 'self'; img-src 'self'; font-src 'self'; " +
            "base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

        /// <summary>The pages that check a password or a code, or send one, before anyone is signed in.</summary>
        private static readonly string[] AccountForms = { "login", "start", "code", "password" };

        // Addresses of this application that are not public, besides those of the conventionally routed controllers
        private static readonly string[] OtherPaths =
        {
            "/app", "/account", "/offline", "/assets", "/api", "/signalr", "/swagger", "/health", "/dev"
        };

        public static void Configure(IServiceCollection services, IConfiguration configuration)
        {
            // Canonical links come from this setting, never from the request's Host header, which the visitor chooses
            services.AddSingleton(new PublicSiteAddress(
                configuration.GetRequired("App:ServerRootAddress"), configuration.GetRequired("App:ClientRootAddress")));
            services.Configure<ContactOptions>(configuration.GetSection("App:Contact"));
            services.AddTransient<PublicContacts>();
            var protection = services.AddDataProtection().SetApplicationName("Nabda");
            // Without a folder that outlives the process, patients lose a booking they have not confirmed at each restart
            var keysPath = configuration["DataProtection:KeysPath"];
            if (!string.IsNullOrWhiteSpace(keysPath))
            {
                protection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
            }

            services.AddSingleton<GuestCookies>();
            services.AddRazorPages(options => AddLanguageRoutes(options.Conventions));

            // Arabic text stays text in the HTML instead of one character reference per letter
            services.AddSingleton(HtmlEncoder.Create(UnicodeRanges.All));
        }

        /// <summary>
        /// Goes before everything that concerns the portal and the API, including the fallback to the Angular client.
        /// </summary>
        public static void Use(IApplicationBuilder app, IWebHostEnvironment env, IConfiguration configuration)
        {
            var reserved = OtherPaths
                .Concat(app.ApplicationServices.GetRequiredService<IActionDescriptorCollectionProvider>()
                    .ActionDescriptors.Items
                    .OfType<ControllerActionDescriptor>() // Pages have descriptors too
                    .Select(a => a.AttributeRouteInfo?.Template ?? a.RouteValues["controller"])
                    .Where(route => !string.IsNullOrEmpty(route))
                    .Select(route => "/" + route.Split('/')[0]))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(path => new PathString(path))
                .ToArray();

            var limits = CreateRateLimits(configuration);

            app.MapWhen(context => IsPublic(context.Request.Path, reserved), site =>
            {
                UseHeaders(site, env);

                // Error pages carry the status code of the failure and none of its details
                site.UseExceptionHandler("/site-error/500");
                site.UseStatusCodePagesWithReExecute("/site-error/{0}");

                UseCulture(site);
                // Before the limiter: files do not count towards the page limit
                site.UseStaticFiles(new StaticFileOptions
                {
                    // Pages link to files with a version in the address, so such an address never changes
                    OnPrepareResponse = file => file.Context.Response.Headers["Cache-Control"] =
                        file.Context.Request.Query.ContainsKey("v")
                            ? "public, max-age=31536000, immutable"
                            : "public, max-age=86400"
                });
                site.UseRouting();
                site.UseRateLimiter(limits);
                site.UseEndpoints(endpoints =>
                {
                    endpoints.MapGet("/", context =>
                    {
                        context.Response.Redirect("/" + SiteLanguages.Default, permanent: true);
                        return Task.CompletedTask;
                    });
                    endpoints.MapGet("/robots.txt", context => context.Response.WriteAsync(
                        env.IsProduction()
                            ? "User-agent: *\nAllow: /\n\nSitemap: " + GetSite(context).Root + "/sitemap.xml\n"
                            : "User-agent: *\nDisallow: /\n"));
                    endpoints.MapGet("/sitemap.xml", WriteSitemapAsync);
                    endpoints.MapGet("/public/photos/{id:guid}", WritePhotoAsync);
                    // Short, for a card or a phone call
                    endpoints.MapGet("/doctors/{slug}", context =>
                    {
                        context.Response.Redirect(
                            PublicSiteAddress.DoctorPath(
                                SiteLanguages.Default, Uri.EscapeDataString((string)context.Request.RouteValues["slug"])),
                            permanent: true);
                        return Task.CompletedTask;
                    });
                    endpoints.MapRazorPages();
                });
            });
        }

        private static PublicSiteAddress GetSite(HttpContext context)
        {
            return context.RequestServices.GetRequiredService<PublicSiteAddress>();
        }

        /// <summary>Every page that search engines may show, in each language. Doctors are listed as they are now.</summary>
        private static async Task WriteSitemapAsync(HttpContext context)
        {
            var root = GetSite(context).Root;
            var slugs = await context.RequestServices.GetRequiredService<IPublicDoctorAppService>().GetSlugsAsync();
            var lists = await context.RequestServices.GetRequiredService<IPublicDirectoryAppService>().GetListPagesAsync();
            var pages = new Func<string, string>[]
                {
                    language => "/" + language, PublicSiteAddress.AboutPath, PublicSiteAddress.ContactPath
                }
                .Concat(PrivacyPolicy.IsApproved
                    ? new Func<string, string>[] { PublicSiteAddress.PrivacyPath }
                    : new Func<string, string>[0])
                // Without a doctor the search page is not for search engines
                .Concat(slugs.Take(1).Select(_ => (Func<string, string>)PublicSiteAddress.SearchPath))
                .Concat(lists.Select(l => (Func<string, string>)(language =>
                    PublicSiteAddress.ListPath(language, l.SpecialtySlug, l.PlaceSlug))))
                .Concat(slugs.Select(slug => (Func<string, string>)(language => PublicSiteAddress.DoctorPath(language, slug))));

            XNamespace sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            var document = new XElement(sitemap + "urlset", new XAttribute(XNamespace.Xmlns + "xhtml", xhtml),
                pages.SelectMany(page => SiteLanguages.All.Select(language => new XElement(sitemap + "url",
                    new XElement(sitemap + "loc", root + page(language)),
                    SiteLanguages.All.Select(other => new XElement(xhtml + "link",
                        new XAttribute("rel", "alternate"),
                        new XAttribute("hreflang", other),
                        new XAttribute("href", root + page(other))))))));

            context.Response.ContentType = "application/xml; charset=utf-8";
            await context.Response.WriteAsync(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" + document.ToString(SaveOptions.DisableFormatting));
        }

        private static async Task WritePhotoAsync(HttpContext context)
        {
            var photo = await context.RequestServices.GetRequiredService<IPublicDoctorAppService>()
                .FindPhotoAsync(Guid.Parse((string)context.Request.RouteValues["id"]));
            if (photo == null)
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            using (photo.Content)
            {
                context.Response.ContentType = photo.ContentType;
                context.Response.ContentLength = photo.Content.Length;
                // The photo behind an address never changes, but the page can be hidden
                context.Response.Headers["Cache-Control"] = "public, max-age=3600";
                await photo.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
            }
        }

        /// <summary>
        /// An address that nothing else owns is public, so that an unknown one gets a 404 instead of the
        /// Angular client. An unknown address with a file extension never reached the client, and is left as it was.
        /// </summary>
        private static bool IsPublic(PathString path, PathString[] reserved)
        {
            if (path.StartsWithSegments("/public") || path.Equals("/robots.txt", StringComparison.OrdinalIgnoreCase)
                || path.Equals("/sitemap.xml", StringComparison.OrdinalIgnoreCase)
                || SiteLanguages.All.Any(language => path.StartsWithSegments("/" + language)))
            {
                return true;
            }

            return !reserved.Any(prefix => path.StartsWithSegments(prefix)) && !Path.HasExtension(path.Value);
        }

        /// <summary>
        /// Puts /ar or /en in front of every page, so a new page needs nothing for it. Any other language matches
        /// no page. The error page is left out: it is reached only from a failed request.
        /// </summary>
        private static void AddLanguageRoutes(PageConventionCollection conventions)
        {
            var languages = string.Join("|", SiteLanguages.All);

            conventions.AddFolderRouteModelConvention("/", model =>
            {
                if (model.ViewEnginePath == "/Error")
                {
                    return;
                }

                // An index page answers at its folder only, not also at /Index
                if (model.Selectors.Count > 1)
                {
                    foreach (var selector in model.Selectors
                        .Where(s => s.AttributeRouteModel.Template.EndsWith("Index", StringComparison.Ordinal))
                        .ToList())
                    {
                        model.Selectors.Remove(selector);
                    }
                }

                foreach (var selector in model.Selectors)
                {
                    selector.AttributeRouteModel.Template = AttributeRouteModel.CombineTemplates(
                        $"{{lang:regex(^({languages})$)}}", selector.AttributeRouteModel.Template);
                }
            });
        }

        private static void UseHeaders(IApplicationBuilder app, IWebHostEnvironment env)
        {
            app.Use((context, next) =>
            {
                // Added when the response starts, so that the exception handler cannot clear them
                context.Response.OnStarting(() =>
                {
                    var headers = context.Response.Headers;
                    headers["Content-Security-Policy"] = ContentSecurityPolicy;
                    headers["X-Content-Type-Options"] = "nosniff";
                    headers["X-Frame-Options"] = "DENY";
                    headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                    headers["Permissions-Policy"] = "camera=(), geolocation=(), microphone=(), payment=()";
                    headers["Cross-Origin-Opener-Policy"] = "same-origin";

                    if (context.Response.StatusCode >= 400)
                    {
                        headers["Cache-Control"] = "no-store";
                    }
                    else if (!headers.ContainsKey("Cache-Control"))
                    {
                        headers["Cache-Control"] = "no-cache"; // Ask again every time
                    }

                    if (!env.IsProduction())
                    {
                        headers["X-Robots-Tag"] = "noindex, nofollow";
                    }

                    return Task.CompletedTask;
                });

                return next();
            });
        }

        /// <summary>Sets the request's culture from its address, never from a cookie or a header.</summary>
        private static void UseCulture(IApplicationBuilder app)
        {
            app.Use((context, next) =>
            {
                // An error page takes the language of the address that failed
                var path = context.Features.Get<IStatusCodeReExecuteFeature>()?.OriginalPath
                           ?? context.Features.Get<IExceptionHandlerPathFeature>()?.Path
                           ?? context.Request.Path.Value;
                var language = SiteLanguages.FromPath(path);

                CultureInfo.CurrentCulture = SiteLanguages.FormattingCulture(language);
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);

                return next();
            });
        }

        /// <summary>One limit per client IP, apart from the API's limits.</summary>
        private static RateLimiterOptions CreateRateLimits(IConfiguration configuration)
        {
            return new RateLimiterOptions
            {
                RejectionStatusCode = StatusCodes.Status429TooManyRequests,
                OnRejected = RateLimitingConfigurer.OnRejected,
                GlobalLimiter = PartitionedRateLimiter.CreateChained(
                    RateLimitingConfigurer.CreateIpLimiter(
                        configuration, "PageReports",
                        context => IsFirstPass(context) && HttpMethods.IsPost(context.Request.Method)
                                   && SiteLanguages.All.Any(l => context.Request.Path.StartsWithSegments($"/{l}/report"))),
                    RateLimitingConfigurer.CreateIpLimiter(
                        configuration, "PatientAccounts",
                        context => IsFirstPass(context) && HttpMethods.IsPost(context.Request.Method)
                                   && SiteLanguages.All.Any(l => AccountForms.Any(f =>
                                       context.Request.Path.StartsWithSegments($"/{l}/account/{f}")))),
                    RateLimitingConfigurer.CreateIpLimiter(configuration, "Pages", IsFirstPass))
            };
        }

        /// <summary>The second pass, which renders an error page, must not be rejected again.</summary>
        private static bool IsFirstPass(HttpContext context)
        {
            return context.Features.Get<IStatusCodeReExecuteFeature>() == null
                   && context.Features.Get<IExceptionHandlerFeature>() == null;
        }
    }
}
