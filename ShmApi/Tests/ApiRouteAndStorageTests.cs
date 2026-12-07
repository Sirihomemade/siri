using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ShmApi.Config;
using ShmApi.Controllers;
using Xunit;

namespace ShmApi.Tests;

public sealed class ApiRouteAndStorageTests
{
    [Fact]
    public void GoogleSignInEntryPointsUseDistinctRoutes()
    {
        Assert.Equal(
            "/api/auth/google/start",
            GetRoute(
                typeof(ShmApi.Controllers.Auth.AuthController),
                nameof(ShmApi.Controllers.Auth.AuthController.Google)));
        Assert.Equal(
            "/api/auth/google",
            GetRoute(
                typeof(ShmApi.Controllers.Auth.AuthController),
                nameof(ShmApi.Controllers.Auth.AuthController.GoogleLogin)));
    }

    [Fact]
    public void ProductMutationsRequireAdministratorPolicy()
    {
        AssertAdminPolicy(typeof(ShmApi.Controllers.Products.ShmProductsController).GetMethod("CreateProduct")!);
        AssertAdminPolicy(typeof(ShmApi.Controllers.Products.ShmProductsController).GetMethod("UpdateProduct")!);
        AssertAdminPolicy(typeof(ShmApi.Controllers.Products.ShmProductsController).GetMethod("DeleteProduct")!);
        AssertAdminPolicy(typeof(ShmApi.Controllers.Products.ProductsController).GetMethod("Create")!);
    }

    [Fact]
    public void ShiprocketOrderAndShipmentDetailsRoutesIncludeTheirDocumentedIds()
    {
        Assert.Contains(
            "orders/show/{order_id}",
            typeof(ShmApi.Controllers.Shiprocket.ShmShiprocketOrdersController)
                .GetMethod("GetSpecificOrderDetailsById")!
                .GetCustomAttributes<HttpGetAttribute>()
                .Select(attribute => attribute.Template));
        Assert.Contains(
            "shipments/{shipment_id}",
            typeof(ShmApi.Controllers.Shiprocket.ShmShiprocketShipmentsController)
                .GetMethod("GetDetailsOfSpecificShipmentById")!
                .GetCustomAttributes<HttpGetAttribute>()
                .Select(attribute => attribute.Template));
    }

    [Fact]
    public void AllShiprocketControllerEndpointsUseTheExternalRouteAndHaveNoVerbPathConflicts()
    {
        var controllers = typeof(ShmApi.Controllers.Shiprocket.ShiprocketController).Assembly
            .GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract &&
                type.Namespace?.StartsWith("ShmApi.Controllers.Shiprocket", StringComparison.Ordinal) == true &&
                typeof(ControllerBase).IsAssignableFrom(type))
            .ToArray();
        var mappings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var endpointCount = 0;

        foreach (var controller in controllers)
        {
            var baseRoute = controller.GetCustomAttributes<RouteAttribute>(inherit: true).Single().Template;
            Assert.Equal("v1/external", baseRoute);
            AssertAdminPolicy(controller);

            // This compatibility controller exposes one wildcard proxy whose verbs are
            // declared through AcceptVerbs rather than an HttpMethodAttribute.
            if (controller == typeof(ShmApi.Controllers.Shiprocket.ShiprocketController))
            {
                var proxy = controller.GetMethod("Proxy")!;
                var verbs = proxy.GetCustomAttributes<AcceptVerbsAttribute>().Single().HttpMethods;
                Assert.Contains(proxy.GetCustomAttributes<RouteAttribute>(), route => route.Template == "{**route}");
                Assert.Equal(new[] { "GET", "POST", "PUT", "PATCH", "DELETE" }, verbs);
                continue;
            }

            var actions = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>(inherit: true)
                    .Select(attribute => (Method: method, Attribute: attribute)))
                .ToArray();
            Assert.NotEmpty(actions);

            foreach (var (method, attribute) in actions)
            {
                Assert.False(string.IsNullOrWhiteSpace(attribute.Template), $"{controller.Name}.{method.Name} has no route template.");
                foreach (var verb in attribute.HttpMethods)
                {
                    var path = $"{baseRoute!.TrimEnd('/')}/{attribute.Template!.TrimStart('/')}";
                    Assert.True(mappings.Add($"{verb} {path}"), $"Duplicate Shiprocket endpoint: {verb} {path}");
                    endpointCount++;
                }
            }
        }

        Assert.Equal(81, endpointCount);
    }

    [Fact]
    public void CrmAndCheckoutPricingMutationsRequireAdministratorPolicy()
    {
        AssertAdminPolicy(typeof(ShmApi.Controllers.Crm.ShmCrmController));
        AssertAdminPolicy(typeof(ShmApi.Controllers.Checkout.ShmCheckoutController).GetMethod("UpdatePricing")!);
    }

    [Fact]
    public void FooterSettingsArePubliclyReadableAndAdminManaged()
    {
        var controller = typeof(ShmStoreController);
        var get = controller.GetMethod(nameof(ShmStoreController.GetFooterSettings))!;
        var patch = controller.GetMethod(nameof(ShmStoreController.UpdateFooterSettings))!;

        Assert.Equal("api/storefront/footer-settings", get.GetCustomAttributes<HttpGetAttribute>().Single().Template);
        Assert.NotEmpty(get.GetCustomAttributes<AllowAnonymousAttribute>());
        Assert.Equal("api/crm/storefront/footer-settings", patch.GetCustomAttributes<HttpPatchAttribute>().Single().Template);
        AssertAdminPolicy(patch);
    }

    [Theory]
    [InlineData("http://instagram.com/example")]
    [InlineData("javascript:alert(1)")]
    public async Task FooterSettingsRejectNonHttpsSocialLinks(string url)
    {
        var path = Path.Combine(Path.GetTempPath(), $"shmapi-footer-{Guid.NewGuid():N}.json");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DATA_FILE"] = path })
            .Build();
        try
        {
            var controller = new ShmStoreController(new ShmApi.Services.JsonStorageService(configuration));
            var response = await controller.UpdateFooterSettings(new ShmApi.Models.StorefrontFooterSettings
            {
                SocialLinks = [new() { Platform = "Instagram", Url = url }]
            });

            Assert.IsType<BadRequestObjectResult>(response.Result);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public async Task FooterSettingsAcceptPinterestSocialLinks()
    {
        var path = Path.Combine(Path.GetTempPath(), $"shmapi-footer-{Guid.NewGuid():N}.json");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DATA_FILE"] = path })
            .Build();
        try
        {
            var controller = new ShmStoreController(new ShmApi.Services.JsonStorageService(configuration));
            var response = await controller.UpdateFooterSettings(new ShmApi.Models.StorefrontFooterSettings
            {
                SocialLinks = [new() { Platform = "Pinterest", Url = "https://pinterest.com/example" }]
            });

            Assert.IsType<OkObjectResult>(response.Result);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void AddShmInfrastructureRegistersLegacyStorage()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Database:Provider"] = "SqlServer"
            })
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddShmInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var storage = provider.GetRequiredService<ShmApi.Services.IStorageService>();

        Assert.IsType<ShmApi.Services.JsonStorageService>(storage);
    }

    [Fact]
    public void AddShmInfrastructureRegistersLegacyRazorpayService()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>())
            .Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddShmInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var service = provider.GetRequiredService<ShmApi.Services.IRazorpayService>();

        Assert.IsType<ShmApi.Services.RazorpayService>(service);
    }

    private static string GetRoute(Type controllerType, string actionName)
    {
        var controllerRoute = controllerType.GetCustomAttributes(typeof(RouteAttribute), true)
            .Cast<RouteAttribute>()
            .Single()
            .Template;
        var actionRoute = controllerType.GetMethod(actionName)!
            .GetCustomAttributes(typeof(HttpGetAttribute), true)
            .Cast<HttpGetAttribute>()
            .Single()
            .Template;

        return $"/{controllerRoute?.Trim('/')}/{actionRoute?.Trim('/')}";
    }

    private static void AssertAdminPolicy(MemberInfo member)
    {
        var authorization = member.GetCustomAttributes<AuthorizeAttribute>(inherit: true)
            .SingleOrDefault(attribute => attribute.Policy == "Administrators");

        Assert.NotNull(authorization);
    }
}
