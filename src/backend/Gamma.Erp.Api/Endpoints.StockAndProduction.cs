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
    private static void MapStockAndProduction(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder pos, RouteGroupBuilder stock, RouteGroupBuilder production)
    {
        stock.MapPost("/convert", (Gamma.Erp.Services.Stock.UnitConversionService s, Gamma.Erp.Services.Stock.ConvertStockRequest convert, CancellationToken ct) => s.ConvertAsync(convert, ct));
        stock.MapGet("/convert/types", (Gamma.Erp.Services.Stock.ProductionService s, CancellationToken ct) => s.TypesOfAsync("unit-split", ct));
        stock.MapGet("/factor", async (Gamma.Erp.Services.Stock.UnitConversionService s, Guid from, Guid to, Guid? product, CancellationToken ct) =>
            await s.FactorAsync(from, to, product, ct) is { } f ? Results.Ok(f) : Results.NotFound());
        production.MapGet("/calculate", (Gamma.Erp.Services.Stock.ProductionService s, Guid product, Guid unit, decimal quantity, Guid? costCenter, CancellationToken ct) =>
            s.CalculateAsync(product, unit, quantity, costCenter, ct));
        production.MapPost("/", (Gamma.Erp.Services.Stock.ProductionService s, Gamma.Erp.Services.Stock.ProduceRequest produce, CancellationToken ct) => s.ProduceAsync(produce, ct));
        production.MapGet("/orders", (Gamma.Erp.Services.Stock.ProductionService s, Guid type, CancellationToken ct) => s.OrdersToProduceAsync(type, ct));
        production.MapGet("/order-types", (Gamma.Erp.Services.Stock.ProductionService s, CancellationToken ct) => s.OrderTypesAsync(ct));
        production.MapGet("/types", (Gamma.Erp.Services.Stock.ProductionService s, string kind, CancellationToken ct) => s.TypesOfAsync(kind, ct));
        production.MapGet("/held", (Gamma.Erp.Services.Stock.ProductionService s, Guid costCenter, Guid product, Guid unit, CancellationToken ct) => s.HeldAsync(costCenter, product, unit, ct));
        // Disassembly: a product taken apart by its recipe read backwards; what is not recovered is waste.
        production.MapGet("/disassemble/calculate", (Gamma.Erp.Services.Stock.ProductionService s, Guid product, Guid unit, decimal quantity, Guid? costCenter,
            CancellationToken ct) => s.CalculateDisassemblyAsync(product, unit, quantity, costCenter, ct));
        production.MapPost("/disassemble", (Gamma.Erp.Services.Stock.ProductionService s, Gamma.Erp.Services.Stock.DisassembleRequest take, CancellationToken ct) =>
            s.DisassembleAsync(take, ct));
        production.MapPost("/orders/{id:guid}", (Gamma.Erp.Services.Stock.ProductionService s, Guid id, Guid costCenter, DateOnly? date, CancellationToken ct) =>
            s.ProduceOrderAsync(id, costCenter, date, ct));
        pos.MapPost("/bills/pay", (Gamma.Erp.Services.Pos.PosService s, Gamma.Erp.Services.Pos.PayBillsRequest pay, CancellationToken ct) => s.PayAsync(pay, ct));
    }
}
