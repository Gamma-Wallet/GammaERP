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
    private static void MapConfigurationAndRights(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder documents, RouteGroupBuilder packUpdates, RouteGroupBuilder config)
    {
        // The company's configuration rows (the engine's rules), read and written as plain JSON; the query string filters by column.
        // Pack updates: new and changed configuration rows for a company made before them, previewed and applied by an administrator.
        packUpdates.MapGet("/", (Gamma.Erp.Api.Setup.PackUpdateService s, CancellationToken ct) => s.ListAsync(ct));
        packUpdates.MapGet("/{name}", (Gamma.Erp.Api.Setup.PackUpdateService s, string name, CancellationToken ct) => s.PlanAsync(name, ct));
        packUpdates.MapPost("/{name}/apply", (Gamma.Erp.Api.Setup.PackUpdateService s, string name, CancellationToken ct) => s.ApplyAsync(name, ct));

        config.MapGet("/", () => Gamma.Erp.Services.Configuration.ConfigurationService.Models.Keys.Order()).AnyUser("only the names of the configuration models");
        config.MapGet("/{model}", (Gamma.Erp.Services.Configuration.ConfigurationService s, HttpContext http, string model, CancellationToken ct) =>
            s.ListAsync(model, http.Request.Query.Where(q => q.Key != "language").ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.OrdinalIgnoreCase), ct)).ServiceChecks("ConfigurationService: only the company's configuration rows; the menu's rows for administrators only");
        // What a screen needs to edit a model (B6): its columns, and the rows a link column may point at.
        config.MapGet("/{model}/schema", (Gamma.Erp.Services.Configuration.ConfigurationService s, string model) => s.Schema(model)).AnyUser("only the columns of a configuration model, no rows");
        // all=true: every row, not the first 200 (a table naming its cells); ids=a,b: only those rows (a form naming its current value).
        config.MapGet("/{model}/choices/{column}", (Gamma.Erp.Services.Configuration.ConfigurationService s, string model, string column, string? search,
            string? language, bool? all, string? ids, CancellationToken ct) => s.ChoicesAsync(model, column, search, language ?? "en", ct, all ?? false,
            ids is null ? null : [.. ids.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(i => Guid.TryParse(i, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty)])).ServiceChecks("ConfigurationSchema: only rows of the company's configuration nodes (and its group's charts for posting group lines)");
        config.MapGet("/{model}/{id:guid}", async (Gamma.Erp.Services.Configuration.ConfigurationService s, string model, Guid id, CancellationToken ct) =>
            await s.RowAsync(model, id, ct) is { } row ? Results.Ok(row) : Results.NotFound()).ServiceChecks("ConfigurationService: only the company's configuration rows; the menu's rows for administrators only");
        config.MapPost("/{model}", (Gamma.Erp.Services.Configuration.ConfigurationService s, string model, System.Text.Json.Nodes.JsonObject row, CancellationToken ct) =>
            s.SaveAsync(model, row, ct)).ServiceChecks("ConfigurationService: administrators only");
        config.MapDelete("/{model}/{id:guid}", async (Gamma.Erp.Services.Configuration.ConfigurationService s, string model, Guid id, CancellationToken ct) =>
            await s.DeleteAsync(model, id, ct) ? Results.NoContent() : Results.NotFound()).ServiceChecks("ConfigurationService: administrators only");
        documents.MapGet("/types/{id:guid}/settings", async (Gamma.Erp.Services.Configuration.ConfigurationService s, Guid id, CancellationToken ct) =>
            await s.DocumentTypeAsync(id, ct) is { } settings ? Results.Ok(settings) : Results.NotFound()).RequireScreen("document-types");
        documents.MapGet("/types/{id:guid}/users", (Gamma.Erp.Services.Configuration.ConfigurationService s, Guid id, CancellationToken ct) => s.DocumentTypeUsersAsync(id, ct)).RequireScreen("document-types");
        documents.MapPut("/types/{id:guid}/settings", (Gamma.Erp.Services.Configuration.ConfigurationService s, Guid id,
            Gamma.Erp.Services.Configuration.DocumentTypeSettings settings, CancellationToken ct) => s.SetDocumentTypeAsync(id, settings, ct)).ServiceChecks("ConfigurationService: administrators only");
        documents.MapPost("/types/group-journal", (Gamma.Erp.Services.Configuration.GroupJournals s, Gamma.Erp.Services.Configuration.GroupJournalInput input,
            CancellationToken ct) => s.MakeAsync(input, ct)).ServiceChecks("GroupJournals: administrators only");

        // Who may do what: rights per user or role, where a user works, passwords.
        // The whole menu and what a user or role was given of it: for administrators only.
        api.MapGet("/users/{id:guid}/menu", (MenuRightsService s, Guid id, string? language, CancellationToken ct) => s.RightsAsync(id, null, language ?? "en", ct)).ServiceChecks("MenuRightsService: administrators only").WithTags("access");
        api.MapPut("/users/{id:guid}/menu", async (MenuRightsService s, Guid id, Guid[] menu, CancellationToken ct) =>
        {
            await s.SetAsync(id, null, menu, ct);
            return Results.NoContent();
        }).ServiceChecks("MenuRightsService: administrators only").WithTags("access");
        api.MapGet("/roles/{id:guid}/menu", (MenuRightsService s, Guid id, string? language, CancellationToken ct) => s.RightsAsync(null, id, language ?? "en", ct)).ServiceChecks("MenuRightsService: administrators only").WithTags("access");
        api.MapPut("/roles/{id:guid}/menu", async (MenuRightsService s, Guid id, Guid[] menu, CancellationToken ct) =>
        {
            await s.SetAsync(null, id, menu, ct);
            return Results.NoContent();
        }).ServiceChecks("MenuRightsService: administrators only").WithTags("access");
        api.MapGet("/users/{id:guid}/rights", (Gamma.Erp.Api.Auth.AccessService s, Guid id, CancellationToken ct) => s.RightsAsync(id, null, ct)).RequireAdministrator().WithTags("access");
        api.MapPut("/users/{id:guid}/rights", (Gamma.Erp.Api.Auth.AccessService s, Guid id, Gamma.Erp.Api.Auth.RightDto[] rights, CancellationToken ct) =>
            s.SetRightsAsync(id, null, rights, ct)).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapGet("/roles/{id:guid}/rights", (Gamma.Erp.Api.Auth.AccessService s, Guid id, CancellationToken ct) => s.RightsAsync(null, id, ct)).RequireAdministrator().WithTags("access");
        api.MapPut("/roles/{id:guid}/rights", (Gamma.Erp.Api.Auth.AccessService s, Guid id, Gamma.Erp.Api.Auth.RightDto[] rights, CancellationToken ct) =>
            s.SetRightsAsync(null, id, rights, ct)).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapGet("/users/{id:guid}/cost-centers", (Gamma.Erp.Api.Auth.AccessService s, Guid id, CancellationToken ct) => s.CostCentersAsync(id, ct)).RequireAdministrator().WithTags("access");
        api.MapPut("/users/{id:guid}/cost-centers", (Gamma.Erp.Api.Auth.AccessService s, Guid id, Guid[] costCenters, CancellationToken ct) =>
            s.SetCostCentersAsync(id, costCenters, ct)).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapPost("/account/password", async (Gamma.Erp.Api.Auth.AccessService s, Gamma.Erp.Api.Auth.PasswordChange change, CancellationToken ct) =>
        {
            await s.ChangePasswordAsync(change, ct);
            return Results.NoContent();
        }).AnyUser("the signed-in user's own password").WithTags("access");
        api.MapPut("/account/language", async (Gamma.Erp.Api.Auth.AccessService s, Gamma.Erp.Api.Auth.LanguageChoice choice, CancellationToken ct) =>
        {
            await s.SetLanguageAsync(choice, ct);
            return Results.NoContent();
        }).AnyUser("the signed-in user's own language").WithTags("access");
        api.MapGet("/account/rights", (Gamma.Erp.Api.Auth.AccessService s, CancellationToken ct) => s.MyRightsAsync(ct)).AnyUser("the signed-in user's own rights").WithTags("access");
        api.MapPut("/users/{id:guid}/username", async (Gamma.Erp.Api.Auth.AccessService s, Guid id, Gamma.Erp.Api.Auth.UsernameChange change, CancellationToken ct) =>
        {
            await s.SetUsernameAsync(id, change, ct);
            return Results.NoContent();
        }).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapGet("/users/{id:guid}/email", (Gamma.Erp.Api.Auth.AccessService s, Guid id, CancellationToken ct) => s.EmailAsync(id, ct)).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapGet("/users/{id:guid}/sign-in", (Gamma.Erp.Api.Auth.AccessService s, Guid id, CancellationToken ct) => s.SignInAsync(id, ct)).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapPut("/users/{id:guid}/email", async (Gamma.Erp.Api.Auth.AccessService s, Guid id, Gamma.Erp.Api.Auth.UserEmail change, CancellationToken ct) =>
        {
            await s.SetEmailAsync(id, change, ct);
            return Results.NoContent();
        }).ServiceChecks("AccessService: administrators only").WithTags("access");
        api.MapPost("/users/{id:guid}/password", async (Gamma.Erp.Api.Auth.AccessService s, Guid id, Gamma.Erp.Api.Auth.PasswordReset reset, CancellationToken ct) =>
        {
            await s.ResetPasswordAsync(id, reset, ct);
            return Results.NoContent();
        }).ServiceChecks("AccessService: administrators only").WithTags("access");
    }
}
