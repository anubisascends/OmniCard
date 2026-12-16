using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Data;

namespace OmniCard.Tests.Web.Personal;

/// <summary>OmniCard Personal has no register: the Register / Counter pages, register shifts and counter returns are
/// closed there (404 from the API, the permissions that would show them dropped for everyone).</summary>
public class RegisterEditionGatingTests
{
    public static TheoryData<Type> RegisterControllers => new()
    {
        typeof(CounterController),          // carts, ad-hoc items, barcode lookup, departments, checkout, registers
        typeof(RegisterShiftsController),
        typeof(OrderReturnsController),
    };

    [Theory]
    [MemberData(nameof(RegisterControllers))]
    public void RegisterControllers_AreServerEditionOnly(Type controller) =>
        Assert.NotNull(controller.GetCustomAttribute<ServerEditionOnlyAttribute>());

    [Fact]
    public void EveryCounterPermission_IsDroppedInPersonal()
    {
        var counter = Permissions.All.Where(p => p.StartsWith("sales.counter.", StringComparison.Ordinal)).ToList();
        Assert.Contains(Permissions.SalesCounterSell, counter);
        Assert.All(counter, p => Assert.Contains(p, AppEdition.ServerOnlyPermissions));
    }

    [Theory]
    [InlineData(Edition.Personal, true)]
    [InlineData(Edition.Server, false)]
    public void ServerEditionOnly_AnswersNotFound_InPersonal(Edition edition, bool closed)
    {
        var services = new ServiceCollection().AddSingleton(new AppEdition(edition)).BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        var context = new AuthorizationFilterContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>());

        new ServerEditionOnlyAttribute().OnAuthorization(context);

        if (closed) Assert.IsType<NotFoundObjectResult>(context.Result);
        else Assert.Null(context.Result);
    }
}
