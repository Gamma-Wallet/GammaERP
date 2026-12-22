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
    private static void MapPointOfSale(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder pos, RouteGroupBuilder producing, RouteGroupBuilder posSetup)
    {
        // The point of sale: the menus open now, the bills not yet paid, paying them.
        pos.MapGet("/menus/current", (Gamma.Erp.Services.Pos.PosService s, Guid? pointOfSale, TimeOnly? at, string? language, CancellationToken ct) =>
            s.CurrentMenusAsync(pointOfSale, at, language ?? "en", ct));
        pos.MapGet("/shows", (Gamma.Erp.Services.Pos.ReservationService s, Guid pointOfSale, DateOnly? from, string? language, CancellationToken ct) =>
            s.ShowsAsync(pointOfSale, from, language ?? "en", ct));
        pos.MapGet("/shows/{id:guid}/taken", (Gamma.Erp.Services.Pos.ReservationService s, Guid id, CancellationToken ct) => s.TakenAsync(id, ct));
        pos.MapPost("/shows/book", (Gamma.Erp.Services.Pos.ReservationService s, Guid pointOfSale, Gamma.Erp.Services.Pos.BookSeatsRequest book, string? language, CancellationToken ct) =>
            s.BookSeatsAsync(pointOfSale, book, language ?? "en", ct));
        pos.MapPost("/shows/cancel/{bill:guid}", async (Gamma.Erp.Services.Pos.ReservationService s, Guid bill, CancellationToken ct) =>
        {
            await s.CancelSeatsAsync(bill, ct);
            return Results.NoContent();
        });
        pos.MapGet("/stays", (Gamma.Erp.Services.Pos.ReservationService s, Guid pointOfSale, DateOnly from, DateOnly to, CancellationToken ct) => s.StaysAsync(pointOfSale, from, to, ct));
        pos.MapPost("/stays", (Gamma.Erp.Services.Pos.ReservationService s, Guid pointOfSale, Gamma.Erp.Services.Pos.BookStayRequest book, CancellationToken ct) =>
            s.BookStayAsync(pointOfSale, book, ct));
        pos.MapPost("/stays/{id:guid}/check-in", (Gamma.Erp.Services.Pos.ReservationService s, Guid id, CancellationToken ct) => s.CheckInAsync(id, ct));
        pos.MapPost("/stays/{id:guid}/extend", (Gamma.Erp.Services.Pos.ReservationService s, Guid id, DateOnly toDate, CancellationToken ct) => s.ExtendStayAsync(id, toDate, ct));
        pos.MapPost("/stays/{id:guid}/check-out", (Gamma.Erp.Services.Pos.ReservationService s, Guid id, Guid? paymentMethodId, string? language, CancellationToken ct) =>
            s.CheckOutAsync(id, language ?? "en", ct, paymentMethodId));
        pos.MapGet("/stays/{id:guid}/check-out", (Gamma.Erp.Services.Pos.ReservationService s, Guid id, string? language, CancellationToken ct) =>
            s.CheckOutPreviewAsync(id, language ?? "en", ct));
        pos.MapDelete("/stays/{id:guid}", async (Gamma.Erp.Services.Pos.ReservationService s, Guid id, CancellationToken ct) =>
        {
            await s.CancelStayAsync(id, ct);
            return Results.NoContent();
        });
        // The point of sale a place works as (a till works as its shop): null when it is none.
        api.MapGet("/pos/point-of-sale-of", async (Gamma.Erp.Persistence.ErpDbContext db, Guid place, CancellationToken ct) =>
            Results.Ok(new { pointOfSaleId = await Gamma.Erp.Services.Pos.PosPlaces.PointOfSaleOfAsync(db, place, ct) })).AnyUser("which point of sale a place belongs to").WithTags("pos");
        pos.MapGet("/barcodes", (Gamma.Erp.Services.Pos.PosService s, string? language, CancellationToken ct) => s.BarcodesAsync(language ?? "en", ct));
        // A point of sale's settings and places: its register's setup reads them too, so not only the point of sale's own screen.
        // The production point display: produced is said by hand.
        producing.MapGet("/points", (Gamma.Erp.Services.Pos.ProductionDisplay s, string? language, CancellationToken ct) => s.PointsAsync(language ?? "en", ct));
        producing.MapGet("/not-routed", (Gamma.Erp.Services.Pos.ProductionDisplay s, CancellationToken ct) => s.NotRoutedAsync(ct));
        producing.MapGet("/{point:guid}", (Gamma.Erp.Services.Pos.ProductionDisplay s, Guid point, string? language, CancellationToken ct) => s.BoardAsync(point, language ?? "en", ct));
        producing.MapPost("/{point:guid}/produced", async (Gamma.Erp.Services.Pos.ProductionDisplay s, Guid point, Gamma.Erp.Services.Pos.ProductionLinesRequest body, CancellationToken ct) =>
        {
            await s.ProducedAsync(point, body.LineIds, ct);
            return Results.NoContent();
        });
        producing.MapPost("/{point:guid}/undo", async (Gamma.Erp.Services.Pos.ProductionDisplay s, Guid point, Gamma.Erp.Services.Pos.ProductionLinesRequest body, CancellationToken ct) =>
        {
            await s.UndoAsync(point, body.LineIds, ct);
            return Results.NoContent();
        });

        // Orders: sent by a waiter, billed at payment.
        pos.MapGet("/orders/open", (Gamma.Erp.Services.Pos.PosOrders s, Guid type, Guid? table, CancellationToken ct) => s.OpenAsync(type, table, ct));
        pos.MapGet("/orders/items", (Gamma.Erp.Services.Pos.PosOrders s, Guid type, Guid? table, CancellationToken ct) => s.ItemsAsync(type, table, ct));
        pos.MapPost("/orders/bill", (Gamma.Erp.Services.Pos.PosOrders s, Gamma.Erp.Services.Pos.BillOrdersRequest body, CancellationToken ct) => s.BillAsync(body, ct));
        pos.MapDelete("/orders/{id:guid}", async (Gamma.Erp.Services.Pos.PosOrders s, Guid id, CancellationToken ct) =>
        {
            await s.CancelAsync(id, ct);
            return Results.NoContent();
        });

        // Shifts and cash-up, by hand.
        pos.MapGet("/shift/current", (Gamma.Erp.Services.Pos.PosShifts s, Guid pointOfSale, string? language, CancellationToken ct) => s.CurrentAsync(pointOfSale, language ?? "en", ct));
        // Fiskalizimi: the shift service notes the shift; the day's opening cash is reported once the request is done (FiscalFlush), whatever opened it.
        pos.MapPost("/shift/open", (Gamma.Erp.Services.Pos.PosShifts s, Gamma.Erp.Services.Pos.OpenShiftRequest body, string? language, CancellationToken ct) =>
            s.OpenAsync(body, language ?? "en", ct));
        pos.MapGet("/shift/{id:guid}", (Gamma.Erp.Services.Pos.PosShifts s, Guid id, string? language, CancellationToken ct) => s.SummaryAsync(id, language ?? "en", ct));
        pos.MapPost("/shift/{id:guid}/close", (Gamma.Erp.Services.Pos.PosShifts s, Guid id, Gamma.Erp.Services.Pos.CloseShiftRequest body, string? language, CancellationToken ct) => s.CloseAsync(id, body, language ?? "en", ct));
        api.MapGet("/pos-shifts", (Gamma.Erp.Services.Pos.PosShifts s, string? language, CancellationToken ct) => s.ListAsync(language ?? "en", ct)).WithTags("pos").RequireScreen("pos-shifts");
        api.MapGet("/pos-shifts/{id:guid}", (Gamma.Erp.Services.Pos.PosShifts s, Guid id, string? language, CancellationToken ct) => s.SummaryAsync(id, language ?? "en", ct)).WithTags("pos").RequireScreen("pos-shifts");

        posSetup.MapGet("/settings", (Gamma.Erp.Services.Pos.PosService s, Guid? pointOfSale, string? language, CancellationToken ct) =>
            s.SettingsAsync(pointOfSale, language ?? "en", ct)).AnyUser("the settings a till works with, for the till and the document editor");
        posSetup.MapGet("/places", (Gamma.Erp.Services.Pos.PosService s, Guid pointOfSale, string? language, CancellationToken ct) =>
            s.PlacesAsync(pointOfSale, language ?? "en", ct)).AnyUser("the places a till sells from");
        pos.MapGet("/payment-methods", (Gamma.Erp.Services.Pos.PosService s, Guid costCenter, CancellationToken ct) => s.MethodsAtAsync(costCenter, ct));

        // Pay by bank (the founder, 2026-11-14): the QR code for the bank the method's link names, Check bank (one read, by the cashier), and Paid on the
        // chosen bank line, which posts the receipt and matches that line in the same press.
        pos.MapGet("/bank-qr", async (Gamma.Erp.Services.Banking.PosBankPayments s, Guid pointOfSale, Guid paymentMethod, decimal amount, string reference, CancellationToken ct) =>
            await s.QrAsync(pointOfSale, paymentMethod, amount, reference, ct) is { } qr ? Results.Ok(qr) : Results.NoContent());
        // The bank's own word, without reading the bank: the till asks while the QR code is open (every few seconds) and shows "Bank confirmed".
        pos.MapGet("/bank-notices", (Gamma.Erp.Services.Banking.PosBankPayments s, Guid pointOfSale, Guid paymentMethod, decimal amount, string reference, CancellationToken ct) =>
            s.NoticesAsync(pointOfSale, paymentMethod, amount, reference, ct));
        // Check card (a person's press) and a card refund through the payment link.
        pos.MapPost("/card-check", (Gamma.Erp.Services.Banking.PosBankPayments s, Gamma.Erp.Services.Banking.BankCheckRequest check, CancellationToken ct) =>
            s.CheckCardAsync(check.PointOfSaleId, check.PaymentMethodId, check.Amount, check.Reference, ct));
        pos.MapPost("/card-refund", (Gamma.Erp.Services.Banking.PosBankPayments s, CardRefundRequest refund, CancellationToken ct) =>
            s.RefundCardAsync(refund.PayToken, refund.Amount, ct));
        // Check bank: a Bank of Cyprus payment link is asked about at the bank (paid there, it settles as on the payer's return); otherwise the statement is read.
        pos.MapPost("/bank-check", async (Gamma.Erp.Services.Banking.PosBankPayments s, Banking.PaymentLinkSettlement settle, HttpContext http,
            Gamma.Erp.Services.Banking.BankCheckRequest check, CancellationToken ct) =>
        {
            if (await s.CheckLinkAsync(check.PointOfSaleId, check.PaymentMethodId, check.Amount, check.Reference, ct) is { } link)
            {
                await settle.SettleTokenAsync(link.PayToken, ct);
                return link.Lines;
            }

            return await s.CheckAsync(check.PointOfSaleId, check.PaymentMethodId, check.Amount, check.Reference, Psu(http), ct);
        });
        // The till watches its payment request (a link method): paid here by the confirmation, and by which payment.
        pos.MapGet("/payment-links/{payToken}", async (Gamma.Erp.Services.Banking.PaymentLinks s, Visibility visibility, string payToken, CancellationToken ct) =>
            await visibility.CompanyAsync(ct) is { } company && await s.TillStatusAsync(company, payToken, ct) is { } link ? Results.Ok(link) : Results.NotFound());
        pos.MapPost("/bills/pay-by-bank", (Gamma.Erp.Services.Pos.PosService s, Gamma.Erp.Services.Banking.PosBankPayments bank, Gamma.Erp.Services.Banking.FiscalReceipts fiscalReceipts,
            Gamma.Erp.Services.Banking.GammaWalletBills walletBills, Gamma.Erp.Services.Banking.PayByBankRequest request, CancellationToken ct) =>
            PayByBankAsync(s, bank, fiscalReceipts, walletBills, request, ct));
        // The payments' Gamma bills (Waiting, Claimed, Held, Failed), Send again and Check claim (a person's presses).
        pos.MapGet("/wallet-bills", (Gamma.Erp.Services.Banking.GammaWalletBills s, [Microsoft.AspNetCore.Mvc.FromQuery] Guid[] payment, CancellationToken ct) =>
            s.OfPaymentsAsync(payment, ct));
        pos.MapPost("/wallet-bills/{id:guid}/send-again", (Gamma.Erp.Services.Banking.GammaWalletBills s, Guid id, CancellationToken ct) => s.SendAgainAsync(id, ct));
        pos.MapPost("/wallet-bills/{id:guid}/check-claim", (Gamma.Erp.Services.Banking.GammaWalletBills s, Guid id, CancellationToken ct) => s.CheckClaimAsync(id, ct));
        // The bills' fiscal receipts (declared, confirmed or refused) and Send again (a person's press).
        pos.MapGet("/fiscal-receipts", (Gamma.Erp.Services.Banking.FiscalReceipts s, [Microsoft.AspNetCore.Mvc.FromQuery] Guid[] bill, CancellationToken ct) =>
            s.OfBillsAsync(bill, ct));
        pos.MapPost("/fiscal-receipts/{id:guid}/send-again", async (Gamma.Erp.Services.Banking.FiscalReceipts s, Gamma.Erp.Services.Fiscalisation.EasyPosFiscalisation easyPos,
            Gamma.Erp.Services.Banking.GammaWalletBills wallet, Visibility visibility, Guid id, CancellationToken ct) =>
        {
            // Fiskalizimi's receipts (easyPos) are sent again by their own engine, with the same docId and body.
            var receipt = await easyPos.IsEasyPosAsync(id, ct) ? await easyPos.SendAgainAsync(id, ct) : await s.SendAgainAsync(id, ct);
            // The gate opens: a Gamma bill held for this confirmation is sent now.
            if (receipt.Status == "Confirmed" && await visibility.CompanyAsync(ct) is { } company)
            {
                await wallet.ReleaseHeldAsync(company, ct);
            }

            return receipt;
        });
        pos.MapGet("/bills/unpaid", (Gamma.Erp.Services.Pos.PosService s, Guid type, Guid? user, Guid? table, Guid? pointOfSale, CancellationToken ct) =>
            s.UnpaidAsync(type, user, table, ct, pointOfSale));
        // A point of sale's contracts (the founder, 2026-12-20): the till lists its shop's running contracts and bills one to pay it as usual.
        pos.MapGet("/contracts", (Gamma.Erp.Services.Pos.PosService s, Guid pointOfSale, string? search, CancellationToken ct) => s.ContractsAsync(pointOfSale, search, ct));
        pos.MapPost("/contracts/{id:guid}/bill", (Gamma.Erp.Services.Pos.PosService s, Guid id, Guid pointOfSale, CancellationToken ct) => s.BillContractAsync(id, pointOfSale, ct));
    }
}
