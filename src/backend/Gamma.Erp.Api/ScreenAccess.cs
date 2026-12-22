using Gamma.Erp.Services;
using Gamma.Erp.Services.Entities;

namespace Gamma.Erp.Api;

/// <summary>A screen's routes answer whoever has that screen in their menu (Rights › Menu): the menu is the rule on the server too. Administrators pass.</summary>
public static class ScreenAccess
{
    /// <summary>Any of these screens opens the route.</summary>
    public static TBuilder RequireScreen<TBuilder>(this TBuilder route, params string[] screens) where TBuilder : IEndpointConventionBuilder =>
        route.Need(new ScreenAttribute(screens, []));

    /// <summary>Any of these reports (the report screen's parameter) opens the route: a report and its PDF and Excel go together.</summary>
    public static TBuilder RequireReport<TBuilder>(this TBuilder route, params string[] reports) where TBuilder : IEndpointConventionBuilder =>
        route.Need(new ReportAttribute(reports));

    /// <summary>Any of these screens, with one of these parameters, opens the route: e.g. the Set up screen of one register.</summary>
    public static TBuilder RequireScreenWith<TBuilder>(this TBuilder route, string[] screens, string[] parameters) where TBuilder : IEndpointConventionBuilder =>
        route.Need(new ScreenAttribute(screens, parameters));

    /// <summary>Only an administrator opens the route.</summary>
    public static TBuilder RequireAdministrator<TBuilder>(this TBuilder route) where TBuilder : IEndpointConventionBuilder =>
        route.Need(new AdministratorAttribute());
}
