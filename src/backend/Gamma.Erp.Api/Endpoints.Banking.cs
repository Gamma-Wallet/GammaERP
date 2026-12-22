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
    private static void MapBanking(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder connections, RouteGroupBuilder statements)
    {
        // Bank accounts and their connections to the bank (the founder, 2026-11-14): connected by a person, who signs in at the bank and comes back to the
        // return address; nothing reads the bank by itself.
        connections.MapGet("/", (Gamma.Erp.Services.Banking.BankConnections s, string? language, CancellationToken ct) => s.ListAsync(language ?? "en", ct));
        connections.MapGet("/aspsps", (Gamma.Erp.Services.Banking.BankConnections s, string country, CancellationToken ct) => s.AspspsAsync(country, ct));
        connections.MapPut("/{bankId:guid}/account", (Gamma.Erp.Services.Banking.BankConnections s, Guid bankId, Gamma.Erp.Services.Banking.BankAccountInput input, string? language,
            CancellationToken ct) => s.SetAccountAsync(bankId, input, language ?? "en", ct));
        connections.MapPost("/{bankId:guid}/connect", (Gamma.Erp.Services.Banking.BankConnections s, Guid bankId, Gamma.Erp.Services.Banking.BankConnectStart start, string? language,
            CancellationToken ct) => s.StartAsync(bankId, start, language ?? "en", ct));
        connections.MapPost("/finish", (Gamma.Erp.Services.Banking.BankConnections s, Gamma.Erp.Services.Banking.BankConnectFinish finish, string? language, CancellationToken ct) =>
            s.FinishAsync(finish, language ?? "en", ct));
        connections.MapPost("/{bankId:guid}/pick/{accountUid}", (Gamma.Erp.Services.Banking.BankConnections s, Guid bankId, string accountUid, string? language, CancellationToken ct) =>
            s.PickAsync(bankId, accountUid, language ?? "en", ct));
        // Fetched by a person: the read carries their address and browser, so the bank counts it as theirs.
        connections.MapPost("/{bankId:guid}/fetch", (Gamma.Erp.Services.Banking.BankFeeds s, HttpContext http, Guid bankId, DateOnly? from, DateOnly? to, CancellationToken ct) =>
            s.FetchAsync(bankId, from, to, Psu(http), ct));
        connections.MapGet("/{bankId:guid}/ledger-balance", async (Gamma.Erp.Services.Banking.BankFeeds s, Guid bankId, DateOnly until, CancellationToken ct) =>
            Results.Ok(new { until, balance = await s.LedgerBalanceAsync(bankId, until, ct) }));
        connections.MapPost("/{bankId:guid}/disconnect", (Gamma.Erp.Services.Banking.BankConnections s, Guid bankId, string? language, CancellationToken ct) =>
            s.DisconnectAsync(bankId, language ?? "en", ct));

        // Bank statements: uploaded and decided line by line, always by hand.
        statements.MapGet("/", (BankStatements s, string? language, CancellationToken ct) => s.ListAsync(language ?? "en", ct));
        statements.MapGet("/banks", (BankStatements s, string? language, CancellationToken ct) => s.BanksAsync(language ?? "en", ct));
        statements.MapGet("/formats", (BankStatements s, string? language, CancellationToken ct) => s.FormatsAsync(language ?? "en", ct));
        statements.MapPost("/import", async (BankStatements s, IFormFile file, Guid bankId, Guid formatId, CancellationToken ct) =>
        {
            if (file.Length > BankStatements.MaxBytes)
            {
                throw Gamma.Erp.Services.ValidationException.For("file", "The file is too large.");
            }

            await using var content = file.OpenReadStream();
            return await s.ImportAsync(content, file.FileName, bankId, formatId, ct);
        }).DisableAntiforgery();
        statements.MapGet("/{id:guid}/lines", (BankStatements s, Guid id, CancellationToken ct) => s.LinesAsync(id, ct));
        statements.MapDelete("/{id:guid}", async (BankStatements s, Guid id, CancellationToken ct) =>
        {
            await s.RemoveAsync(id, ct);
            return Results.NoContent();
        });
        statements.MapGet("/lines/{id:guid}/choices", (BankStatements s, Guid id, string? language, CancellationToken ct) => s.ChoicesAsync(id, language ?? "en", ct));
        statements.MapPost("/lines/{id:guid}/match/{document:guid}", async (BankStatements s, Guid id, Guid document, CancellationToken ct) =>
        {
            await s.MatchAsync(id, document, ct);
            return Results.NoContent();
        });
        statements.MapPost("/lines/{id:guid}/ignore", async (BankStatements s, Guid id, CancellationToken ct) =>
        {
            await s.IgnoreAsync(id, ct);
            return Results.NoContent();
        });
        statements.MapPost("/lines/{id:guid}/clear", async (BankStatements s, Guid id, CancellationToken ct) =>
        {
            await s.ClearAsync(id, ct);
            return Results.NoContent();
        });
    }
}
