using Abp;
using Abp.Application.Services;
using Abp.Application.Services.Dto;
using Abp.Modules;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.Extensions.DependencyInjection;
using Nabda.Controllers;
using Nabda.Localization;
using Nabda.Models.TokenAuth;
using Nabda.MultiTenancy.Dto;
using Nabda.Users.Dto;
using Nabda.Validation;
using Nabda.Web.Host.Startup;
using Shouldly;
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Nabda.Web.Host.Tests;

/// <summary>Every input of the API has limits, including the inputs added later.</summary>
public class InputLimits_Tests
{
    private static readonly List<PropertyInfo> Properties = new List<PropertyInfo>();

    private static readonly List<string> UnlimitedParameters = new List<string>();

    private static readonly HashSet<Type> InputTypes = new HashSet<Type>();

    static InputLimits_Tests()
    {
        var types = new[] { typeof(NabdaApplicationModule), typeof(TokenAuthController), typeof(Startup.Startup) }
            .SelectMany(t => t.Assembly.GetTypes())
            .Where(t => t.IsClass && !t.IsAbstract)
            // Not in the API: only the Razor pages call these, with limits of their own in the service
            .Where(t => t.GetCustomAttribute<RemoteServiceAttribute>()?.IsEnabled != false);

        foreach (var type in types)
        {
            var isAppService = typeof(IApplicationService).IsAssignableFrom(type);
            if (!isAppService && !typeof(ControllerBase).IsAssignableFrom(type))
            {
                continue;
            }

            // App services inherit actions from ABP. What controllers inherit are helpers, not actions.
            var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                .Where(m => !m.IsSpecialName && m.DeclaringType != typeof(object))
                .Where(m => isAppService || m.DeclaringType.Assembly.GetName().Name.StartsWith("Nabda"));

            foreach (var parameter in methods.SelectMany(m => m.GetParameters()))
            {
                if (parameter.ParameterType == typeof(string) && !HasLengthLimit(parameter.GetCustomAttributes()))
                {
                    UnlimitedParameters.Add($"{type.Name}.{parameter.Member.Name}({parameter.Name})");
                }

                Walk(parameter.ParameterType);
            }
        }
    }

    private static void Walk(Type type)
    {
        if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type))
        {
            var element = type.IsArray ? type.GetElementType() : type.GetGenericArguments().LastOrDefault();
            if (element != null)
            {
                Walk(element);
            }

            return;
        }

        if (type.Namespace?.StartsWith("System") == true || !InputTypes.Add(type))
        {
            return;
        }

        foreach (var property in type.GetProperties().Where(p => p.SetMethod?.IsPublic == true))
        {
            Properties.Add(property);
            Walk(property.PropertyType);
        }
    }

    private static bool HasLengthLimit(IEnumerable<Attribute> attributes)
    {
        return attributes.Any(a => a is StringLengthAttribute || a is MaxLengthAttribute);
    }

    [Fact]
    public void Every_Input_Text_Should_Have_A_Length_Limit()
    {
        InputTypes.ShouldContain(typeof(CreateUserDto), "The scan no longer finds the app service inputs");
        InputTypes.ShouldContain(typeof(PortalLoginModel), "The scan no longer finds the controller inputs");

        Properties
            .Where(p => p.PropertyType == typeof(string) && !HasLengthLimit(p.GetCustomAttributes()))
            .Select(p => $"{p.ReflectedType.Name}.{p.Name}")
            .Concat(UnlimitedParameters)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Every_Sorting_Should_Have_A_List_Of_Allowed_Fields()
    {
        Properties
            .Where(p => p.Name == "Sorting" && p.GetCustomAttribute<AllowedSortingAttribute>() == null)
            .Select(p => p.ReflectedType.Name)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Every_Page_Should_Have_A_Largest_Size()
    {
        var paged = InputTypes.Where(t => typeof(ILimitedResultRequest).IsAssignableFrom(t)).ToList();

        paged.ShouldNotBeEmpty();
        paged
            .Where(t => !Equals(t.GetProperty("MaxResultCount").GetCustomAttribute<RangeAttribute>()?.Maximum, NabdaConsts.MaxPageSize))
            .Select(t => t.Name)
            .ShouldBeEmpty();
    }
}

public class ValidationMessages_Tests
{
    // LocalizationHelper looks in IocManager.Instance, once: ABP must be there before the first text
    private static readonly AbpBootstrapper Abp = StartAbp();

    private static AbpBootstrapper StartAbp()
    {
        var bootstrapper = AbpBootstrapper.Create<TextsModule>();
        bootstrapper.Initialize();
        return bootstrapper;
    }

    [DependsOn]
    public class TextsModule : AbpModule
    {
        public override void PreInitialize()
        {
            NabdaLocalizationConfigurer.Configure(Configuration.Localization);
        }
    }

    [Theory]
    [InlineData("en", "This field is required", "Please enter between 2 and 256 characters", "Invalid email address",
        "Please enter no more than 64 characters")]
    [InlineData("ar", "هذا الحقل مطلوب", "يجب أن يتراوح عدد الأحرف بين 2 و256", "البريد الإلكتروني غير صحيح",
        "يجب ألا يزيد عدد الأحرف على 64")]
    public void Messages_Should_Be_In_The_Language_Of_The_Request(
        string language, string required, string between, string email, string tooLong)
    {
        var errors = Validate(language, new CreateUserDto
        {
            UserName = "a",
            Name = new string('n', 65),
            EmailAddress = "not-an-email"
        });

        errors["Surname"].ShouldBe(required);
        errors["UserName"].ShouldBe(between);
        errors["EmailAddress"].ShouldBe(email);
        errors["Name"].ShouldBe(tooLong);
    }

    [Theory]
    [InlineData("en", "Use at least 2 English letters", "Please enter a number from 1 to 100", "The list cannot be sorted this way")]
    [InlineData("ar", "استخدم حرفين على الأقل", "يرجى إدخال رقم من 1 إلى 100", "لا يمكن ترتيب القائمة بهذه الطريقة")]
    public void Special_Rules_Should_Have_Their_Own_Messages(string language, string tenancyName, string range, string sorting)
    {
        Validate(language, new CreateTenantDto { TenancyName = "1abc" })["TenancyName"].ShouldStartWith(tenancyName);

        var errors = Validate(language, new PagedUserResultRequestDto { MaxResultCount = 101, Sorting = "Password" });

        errors["MaxResultCount"].ShouldBe(range);
        errors["Sorting"].ShouldBe(sorting);
    }

    private static Dictionary<string, string> Validate(string language, object model)
    {
        Abp.ShouldNotBeNull();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddControllers(o => o.ModelMetadataDetailsProviders.Add(new LocalizedValidationMetadataProvider()));

        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(language);
        try
        {
            using (var provider = services.BuildServiceProvider())
            {
                var context = new ActionContext();
                context.HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestServices = provider };
                provider.GetRequiredService<IObjectModelValidator>().Validate(context, null, "", model);

                return context.ModelState
                    .Where(s => s.Value.Errors.Count > 0)
                    .ToDictionary(s => s.Key, s => s.Value.Errors[0].ErrorMessage);
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
