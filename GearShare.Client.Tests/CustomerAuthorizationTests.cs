using System.Reflection;
using GearShare.Client.Data;
using GearShare.Client.Hubs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GearShare.Client.Tests;

public sealed class CustomerAuthorizationTests
{
    // Public browsing pages: home and the catalogue.
    private static readonly HashSet<string> PublicControllers =
        ["HomeController", "CatalogController"];

    public static TheoryData<Type> ClientControllers()
    {
        var data = new TheoryData<Type>();
        foreach (var type in typeof(GearShare.Client.Program).Assembly.GetTypes()
                     .Where(t => !t.IsAbstract && typeof(Controller).IsAssignableFrom(t)))
        {
            data.Add(type);
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(ClientControllers))]
    public void Non_public_controllers_require_the_customer_role(Type controller)
    {
        if (PublicControllers.Contains(controller.Name))
        {
            return;
        }

        var attribute = controller.GetCustomAttribute<AuthorizeAttribute>(inherit: true);

        Assert.NotNull(attribute);
        Assert.Equal(CustomerRoles.Customer, attribute!.Roles);
    }

    [Fact]
    public void Public_controllers_still_exist()
    {
        var names = typeof(GearShare.Client.Program).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
        Assert.Superset(PublicControllers, names);
    }

    [Fact]
    public void Rental_hub_requires_the_customer_role()
    {
        var attribute = typeof(RentalNotificationHub).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(CustomerRoles.Customer, attribute!.Roles);
    }
}
