using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Api.Setup;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Partners;
using Gamma.Erp.Services.Posting;
using Charts = Gamma.Erp.Models.Charts;
using CostCenters = Gamma.Erp.Models.CostCenters;
using Documents = Gamma.Erp.Models.Documents;
using Employees = Gamma.Erp.Models.Employees;
using Opportunities = Gamma.Erp.Models.Opportunities;
using Partners = Gamma.Erp.Models.Partners;
using Products = Gamma.Erp.Models.Products;
using Transactions = Gamma.Erp.Models.Transactions;
using Units = Gamma.Erp.Models.Units;
using Users = Gamma.Erp.Models.Users;

namespace Gamma.Erp.Api;

public static partial class Endpoints
{
    private static void MapAccountAndSkins(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder skins)
    {
        // Posting configuration: the company's scenarios that cannot balance.
        // A further company of a group, from its country's pack or copied from another company of the group.
        // A group's own books (the founder, 2026-10-31: a group behaves as a company): whether it still needs them, and setting them up once.
        // Favourites (the 2026-12-22 redesign): the screens a user pins to the top of the side menu, their own, per company.
        api.MapGet("/account/favourites", (Gamma.Erp.Services.Users.FavouriteService s, CancellationToken ct) => s.MineAsync(ct)).AnyUser("the signed-in user's own favourites").WithTags("account");
        api.MapPost("/account/favourites", (Gamma.Erp.Services.Users.FavouriteService s, Gamma.Erp.Services.Users.NewFavourite made, CancellationToken ct) => s.AddAsync(made, ct)).AnyUser("the signed-in user's own favourites").WithTags("account");
        api.MapPut("/account/favourites/order", (Gamma.Erp.Services.Users.FavouriteService s, Guid[] ids, CancellationToken ct) => s.OrderAsync(ids, ct)).AnyUser("the signed-in user's own favourites").WithTags("account");
        api.MapDelete("/account/favourites/{id:guid}", async (Gamma.Erp.Services.Users.FavouriteService s, Guid id, CancellationToken ct) => { await s.RemoveAsync(id, ct); return Results.NoContent(); })
            .AnyUser("the signed-in user's own favourites").WithTags("account");
        api.MapGet("/account/views", (Gamma.Erp.Services.Users.ViewService s, string? list, CancellationToken ct) => s.OfListAsync(list, ct)).AnyUser("the user's own views and those the company shared").WithTags("account");
        api.MapPost("/account/views", (Gamma.Erp.Services.Users.ViewService s, Gamma.Erp.Services.Users.NewView made, CancellationToken ct) => s.SaveAsync(made, ct)).AnyUser("the signed-in user's own views").WithTags("account");
        api.MapDelete("/account/views/{id:guid}", async (Gamma.Erp.Services.Users.ViewService s, Guid id, CancellationToken ct) => { await s.RemoveAsync(id, ct); return Results.NoContent(); })
            .AnyUser("the signed-in user's own views").WithTags("account");
        // Personal tokens (the founder, 2026-11-04): Claude or a script signs in with one as its user. Each user handles their own; an administrator anyone's.
        api.MapGet("/account/tokens", (Gamma.Erp.Api.Auth.TokenService s, CancellationToken ct) => s.MineAsync(ct)).AnyUser("the signed-in user's own tokens").WithTags("account");
        api.MapPost("/account/tokens", (Gamma.Erp.Api.Auth.TokenService s, Gamma.Erp.Api.Auth.NewUserToken made, CancellationToken ct) => s.MakeAsync(made, ct)).ServiceChecks("TokenService: administrators only").WithTags("account");
        api.MapDelete("/account/tokens/{id:guid}", async (Gamma.Erp.Api.Auth.TokenService s, Guid id, CancellationToken ct) => { await s.RevokeMineAsync(id, ct); return Results.NoContent(); })
            .AnyUser("the signed-in user's own tokens").WithTags("account");
        api.MapGet("/users/{userId:guid}/tokens", (Gamma.Erp.Api.Auth.TokenService s, Guid userId, CancellationToken ct) => s.OfUserAsync(userId, ct)).ServiceChecks("TokenService: administrators only").WithTags("access");
        api.MapDelete("/users/{userId:guid}/tokens/{id:guid}", async (Gamma.Erp.Api.Auth.TokenService s, Guid userId, Guid id, CancellationToken ct) =>
        {
            await s.RevokeOfUserAsync(userId, id, ct);
            return Results.NoContent();
        }).ServiceChecks("TokenService: administrators only").WithTags("access");

        // Skins (the founder, 2026-11-04): the one in use is read by everyone signed in; listing, uploading and choosing are for administrators.
        skins.MapGet("/in-use", (Gamma.Erp.Services.Platform.SkinService s, string? kind, CancellationToken ct) => s.InUseAsync(kind ?? "erp", ct)).AnyUser("the skins in use, which every user's screens are drawn with");
        skins.MapGet("/", (Gamma.Erp.Services.Platform.SkinService s, CancellationToken ct) => s.ListAsync(ct)).AnyUser("the skins in use, which every user's screens are drawn with");
        skins.MapGet("/{id:guid}/file", (Gamma.Erp.Services.Platform.SkinService s, Guid id, CancellationToken ct) => s.FileAsync(id, ct)).AnyUser("the skins in use, which every user's screens are drawn with");
        skins.MapPost("/", (Gamma.Erp.Services.Platform.SkinService s, Gamma.Erp.Services.Platform.SkinFile file, CancellationToken ct) => s.UploadAsync(file, ct)).ServiceChecks("SkinService: administrators only");
        skins.MapPost("/{id:guid}/use", (Gamma.Erp.Services.Platform.SkinService s, Guid id, CancellationToken ct) => s.UseAsync(id, ct)).ServiceChecks("SkinService: administrators only");
        skins.MapPost("/built-in", async (Gamma.Erp.Services.Platform.SkinService s, string kind, CancellationToken ct) => { await s.UseBuiltInAsync(kind, ct); return Results.NoContent(); }).ServiceChecks("SkinService: administrators only");
        skins.MapDelete("/{id:guid}", async (Gamma.Erp.Services.Platform.SkinService s, Guid id, CancellationToken ct) => { await s.DeleteAsync(id, ct); return Results.NoContent(); }).ServiceChecks("SkinService: administrators only");

        api.MapGet("/group-books", async (SetupService s, RequestContext context, CancellationToken ct) =>
            Results.Ok(new { needed = await s.GroupBooksNeededAsync(context, ct) })).AnyUser("only says whether the group books are still to be set up").WithTags("setup");
        api.MapPost("/group-books", async (SetupService s, RequestContext context, GroupBooksRequest request, CancellationToken ct) =>
            Results.Ok(new { rows = await s.SetUpGroupBooksAsync(request, context, ct) })).ServiceChecks("SetupService: an administrator working at the group").WithTags("setup");
        api.MapPost("/group-books/partners", async (SetupService s, RequestContext context, CancellationToken ct) =>
            Results.Ok(new { rows = await s.LinkGroupPartnersAsync(context, ct) })).ServiceChecks("SetupService: an administrator working at the group").WithTags("setup");
        api.MapPost("/companies", async (SetupService s, RequestContext context, CompanyRequest request, CancellationToken ct) =>
            Results.Created("/api/v1/cost-centers", await s.AddCompanyAsync(request, context, ct))).ServiceChecks("SetupService: an administrator working at the corporate").WithTags("setup");

        api.MapGet("/posting/unbalanced-scenarios", async (PostingService s, Visibility v, string? language, CancellationToken ct) =>
            await s.UnbalancedListAsync(await v.CompanyAsync(ct), language ?? "en", ct)).WithTags("posting").RequireReport("unbalanced-scenarios");
    }
}
