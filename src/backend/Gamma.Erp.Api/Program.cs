using Gamma.Erp.Api.Setup;
﻿using Gamma.Erp.Api;
using Gamma.Erp.Api.Auth;
using Gamma.Erp.Api.Mcp;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Partners;
using Gamma.Erp.Services.Posting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

var builder = WebApplication.CreateBuilder(args);
// The build writes the OpenAPI document by starting the app without serving (audit item 23); it never opens the database, so a placeholder will do.
var describingOnly = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";
var connection = builder.Configuration.GetConnectionString("Erp")
    ?? (describingOnly ? "Host=localhost;Database=openapi-document-only" : null)
    ?? throw new InvalidOperationException("Set ConnectionStrings:Erp (environment variable ConnectionStrings__Erp or user secrets); it is never kept in the repository.");

builder.Services.AddErpPersistence(connection);
builder.Services.AddDbContext<AuthDbContext>(options => options
    .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", AuthDbContext.Schema))
    .UseOpenIddict());
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ActingContext>();
builder.Services.AddScoped(sp => sp.GetRequiredService<ActingContext>().Current ?? sp.GetRequiredService<IHttpContextAccessor>().HttpContext?.Items[typeof(RequestContext)] as RequestContext
    ?? throw new InvalidOperationException("No request context: the route is not under /api or the user is not signed in."));
builder.Services.AddScoped<Visibility>();
builder.Services.AddScoped<DocumentService>();
builder.Services.AddScoped<Gamma.Erp.Services.Configuration.StatutoryChartService>();
builder.Services.AddScoped<MenuService>();
builder.Services.AddScoped<HomeService>();
builder.Services.AddScoped(sp => new PostingService(sp.GetRequiredService<ErpDbContext>()));
builder.Services.AddScoped<DepreciationService>();
builder.Services.AddScoped<Gamma.Erp.Services.Stock.SerialService>();
builder.Services.AddScoped<Gamma.Erp.Services.Audit.AuditService>();
builder.Services.AddScoped<Gamma.Erp.Services.Documents.MenuRightsService>();
builder.Services.AddScoped<Gamma.Erp.Services.Reports.DashboardService>();
builder.Services.AddScoped<OpenItems>();
builder.Services.AddScoped<Gamma.Erp.Services.Currencies.CurrencyRevaluation>();
builder.Services.AddScoped<Gamma.Erp.Services.Posting.ChartRemap>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.PaymentRuns>();
builder.Services.AddScoped<Approvals>();
builder.Services.AddScoped<BankStatements>();
builder.Services.AddScoped<RepairService>();
builder.Services.AddScoped<Gamma.Erp.Services.Pos.ProductionDisplay>();
builder.Services.AddScoped<Gamma.Erp.Services.Pos.PosOrders>();
builder.Services.AddScoped<Gamma.Erp.Services.Pos.PosShifts>();
builder.Services.AddScoped<Gamma.Erp.Services.Stock.LotService>();
builder.Services.AddScoped<Gamma.Erp.Services.Opportunities.OpportunityService>();
builder.Services.AddScoped<Gamma.Erp.Services.Platform.SkinService>();
builder.Services.AddScoped<Gamma.Erp.Api.Auth.TokenService>();
builder.Services.AddScoped<Gamma.Erp.Services.Users.FavouriteService>();
builder.Services.AddScoped<Gamma.Erp.Services.Users.ViewService>();
builder.Services.AddScoped<ContractBillingService>();
builder.Services.AddScoped<Gamma.Erp.Services.Reports.YearClosing>();
builder.Services.AddScoped(Gamma.Erp.Api.MigrationSetup.Entities);
builder.Services.AddScoped<Gamma.Erp.Services.Migration.MigrationService>();
builder.Services.AddScoped<PartnerStatisticsService>();
builder.Services.AddScoped<PartnerAccounts>();
builder.Services.AddScoped<Gamma.Erp.Services.Reports.ReportService>();
builder.Services.AddScoped<Gamma.Erp.Services.Reports.StockReportService>();
builder.Services.AddScoped<Gamma.Erp.Services.Currencies.CurrencyService>();
builder.Services.AddScoped<Gamma.Erp.Services.Payroll.PayRates>();
builder.Services.AddScoped<Gamma.Erp.Services.Calculations.CalculationSetup>();
builder.Services.AddScoped<Gamma.Erp.Services.Stock.ProductUnitService>();
builder.Services.AddScoped<Gamma.Erp.Services.Configuration.ConfigurationService>();
builder.Services.AddScoped<Gamma.Erp.Services.Configuration.GroupJournals>();
builder.Services.AddScoped<Gamma.Erp.Api.Auth.AccessService>();
builder.Services.AddScoped<Gamma.Erp.Services.Pos.ReservationService>();
builder.Services.AddScoped(sp => new Gamma.Erp.Services.Pos.PosService(sp.GetRequiredService<ErpDbContext>(), sp.GetRequiredService<Visibility>(),
    sp.GetRequiredService<DocumentService>(), TimeProvider.System));
builder.Services.AddScoped<Gamma.Erp.Services.Printing.PrintService>();
builder.Services.AddScoped(sp => new Gamma.Erp.Services.Stock.UnitConversionService(sp.GetRequiredService<ErpDbContext>(), sp.GetRequiredService<RequestContext>(),
    sp.GetRequiredService<Visibility>(), TimeProvider.System));
builder.Services.AddScoped(sp => new Gamma.Erp.Services.Stock.ProductionService(sp.GetRequiredService<ErpDbContext>(), sp.GetRequiredService<RequestContext>(),
    sp.GetRequiredService<Visibility>(), TimeProvider.System));

// E-mail: the host's mail server (Mail:Host, Mail:Port, Mail:Security, Mail:User, Mail:Password, Mail:From); none set, e-mail is off.
var mail = builder.Configuration.GetSection("Mail");
var mailOptions = new Gamma.Erp.Services.Mail.MailOptions(mail["Host"], mail.GetValue("Port", 587), mail["Security"] ?? "StartTls", mail["User"], mail["Password"], mail["From"]);
builder.Services.AddSingleton(mailOptions);
builder.Services.AddSingleton<Gamma.Erp.Services.Mail.IMailSender>(new Gamma.Erp.Services.Mail.SmtpMailSender(mailOptions));
builder.Services.AddScoped<Gamma.Erp.Services.Mail.MailService>();
builder.Services.AddScoped<SignInService>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddScoped<Gamma.Erp.Api.Setup.SetupService>();

// Files: the store and its limits from the host (Files:Store, Files:Root, Files:MaxBytes, Files:ContentTypes); on disk by default.
var filesSection = builder.Configuration.GetSection("Files");
var fileOptions = new Gamma.Erp.Services.Files.FileOptions(filesSection["Store"] ?? "Disk",
    filesSection["Root"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data", "files"), filesSection.GetValue<long?>("MaxBytes") ?? 10 * 1024 * 1024,
    filesSection.GetSection("ContentTypes").Get<string[]>() is { Length: > 0 } types ? new HashSet<string>(types, StringComparer.OrdinalIgnoreCase)
        : Gamma.Erp.Services.Files.FileOptions.DefaultContentTypes);
builder.Services.AddSingleton(fileOptions);
builder.Services.AddSingleton<Gamma.Erp.Services.Files.IFileStore>(fileOptions.Store switch
{
    "Disk" => new Gamma.Erp.Services.Files.DiskFileStore(fileOptions.Root!),
    var other => throw new InvalidOperationException($"Files:Store {other} is not a file store this host has (Disk)."),
});
builder.Services.AddScoped<Gamma.Erp.Services.Files.FileService>();

// The keys of the sign-in cookies: kept where the host says (DataProtection:KeysFolder, a volume in the container), so a restart or a new
// container does not sign everyone out.
if (builder.Configuration["DataProtection:KeysFolder"] is { Length: > 0 } keysFolder)
{
    var keyRing = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysFolder)).SetApplicationName("gamma-erp");
    // Encrypted on disk with the host's certificate (DataProtection:Certificate), the keys written before it included.
    Gamma.Erp.Api.Auth.KeyRingProtection.Configure(keyRing, builder.Configuration, keysFolder);
}

// Open banking: the same keys seal each company's provider key and bank sessions (lost keys: the key is entered again).
builder.Services.AddDataProtection();
builder.Services.AddSingleton<Gamma.Erp.Services.Banking.ISecretBox, Gamma.Erp.Api.Banking.DataProtectionSecretBox>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.BankProviders>();
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.EnableBankingConnector>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IBankConnector>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.EnableBankingConnector>());
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.BankOfCyprusConnector>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IBankConnector>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.BankOfCyprusConnector>());
builder.Services.AddScoped<Gamma.Erp.Services.Banking.BankConnections>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.BankFeeds>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.PosBankPayments>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.BankNotices>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.PaymentLinks>();
builder.Services.AddSingleton<Gamma.Erp.Api.Banking.PaymentLinkSettlement>();
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.JccConnector>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.CardProviders>();
// The tax authorities (plan 4.3c): one adapter per country; the company's fiscal provider row says which one it uses.
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.GreeceMyDataAdapter>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.CyprusMyDataAdapter>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IFiscalAdapter>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.GreeceMyDataAdapter>());
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IFiscalAdapter>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.CyprusMyDataAdapter>());
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.SpainVeriFactuAdapter>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.PortugalAtcudAdapter>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IFiscalAdapter>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.SpainVeriFactuAdapter>());
builder.Services.AddScoped<Gamma.Erp.Services.Banking.IFiscalAdapter>(sp => sp.GetRequiredService<Gamma.Erp.Services.Banking.PortugalAtcudAdapter>());
builder.Services.AddScoped<Gamma.Erp.Services.Banking.FiscalReceipts>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.FiscalProviders>();
// Fiskalizimi (Albania, the founder 2026-12-19): every posted bill reported through the company's easyPos device, cash reports, supplier invoices.
builder.Services.AddHttpClient<Gamma.Erp.Services.Fiscalisation.EasyPosClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<Gamma.Erp.Services.Fiscalisation.PostedDocuments>();
builder.Services.AddScoped<Gamma.Erp.Services.Fiscalisation.EasyPosFiscalisation>();
builder.Services.AddScoped<Gamma.Erp.Services.Fiscalisation.Fiskalizimi>();
builder.Services.AddScoped<Gamma.Erp.Services.Fiscalisation.SupplierInvoices>();
// E-invoicing through Jinius (the founder 2026-11-28): the company's connection row says where and with which codes.
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.JiniusClient>(c => c.Timeout = TimeSpan.FromSeconds(60));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.EInvoiceProviders>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.EInvoices>();
// Gamma Wallet (plan 4.5): the retailer's access is the company's row; the ERP pushes paid bills.
builder.Services.AddHttpClient<Gamma.Erp.Services.Banking.GammaIntegrationClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddScoped<Gamma.Erp.Services.Banking.WalletProviders>();
builder.Services.AddScoped<Gamma.Erp.Services.Banking.GammaWalletBills>();

// A request with a personal token (Bearer GE_…) is signed in by TokenSignIn; every other one by the sign-in page's tokens (OpenIddict).
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = "Gamma";
        // An unsigned request is answered with where to sign in (RFC 9728), so Claude finds the ERP's sign-in by itself; screens get the same 401.
        options.DefaultChallengeScheme = ModelContextProtocol.AspNetCore.Authentication.McpAuthenticationDefaults.AuthenticationScheme;
    })
    .AddMcp(Gamma.Erp.Api.Mcp.McpSetup.Describe)
    .AddPolicyScheme("Gamma", "Gamma", options => options.ForwardDefaultSelector = http =>
        Gamma.Erp.Api.Auth.TokenSignIn.Carries(http) ? Gamma.Erp.Api.Auth.TokenSignIn.SchemeName : OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme)
    .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, Gamma.Erp.Api.Auth.TokenSignIn>(Gamma.Erp.Api.Auth.TokenSignIn.SchemeName, null)
    .AddCookie(AuthEndpoints.LoginScheme, options =>
    {
        options.LoginPath = "/account/login";
        options.Cookie.Name = "gamma-erp-login";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
    });
builder.Services.AddAuthorization();
builder.Services.AddOpenIddict()
    .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<AuthDbContext>())
    .AddServer(options =>
    {
        options.SetAuthorizationEndpointUris("connect/authorize").SetTokenEndpointUris("connect/token").SetEndSessionEndpointUris("connect/logout");
        // Both discovery addresses (MCP clients ask for the OAuth one), and where a client registers itself (Gamma.Erp.Api.Mcp.McpSetup).
        options.SetConfigurationEndpointUris(".well-known/openid-configuration", ".well-known/oauth-authorization-server");
        // The MCP endpoint's public addresses (Mcp:Resources): Claude names it as the resource it signs in for (RFC 8707).
        options.RegisterResources([.. Gamma.Erp.Api.Mcp.McpSetup.Resources(builder.Configuration)]);
        options.AddEventHandler<OpenIddict.Server.OpenIddictServerEvents.HandleConfigurationRequestContext>(handler => handler.UseInlineHandler(context =>
        {
            context.Metadata["registration_endpoint"] = new OpenIddictParameter(new Uri(context.BaseUri!, "connect/register").AbsoluteUri);
            return default;
        }));
        options.AllowAuthorizationCodeFlow().RequireProofKeyForCodeExchange().AllowRefreshTokenFlow();
        options.RegisterScopes(Scopes.OpenId, Scopes.Profile, Scopes.OfflineAccess);
        options.SetAccessTokenLifetime(TimeSpan.FromMinutes(30));
        // Production keys come from the host, never from the repository: PFX files mounted into the container (Auth:SigningCertificate,
        // Auth:EncryptionCertificate, their password in Auth:CertificatePassword). Without them the keys live only as long as the process,
        // so every restart signs everyone out.
        var auth = builder.Configuration.GetSection("Auth");
        if (builder.Environment.IsDevelopment())
        {
            options.AddDevelopmentEncryptionCertificate().AddDevelopmentSigningCertificate();
        }
        else if (auth["SigningCertificate"] is { Length: > 0 } signing && auth["EncryptionCertificate"] is { Length: > 0 } encryption)
        {
            options.AddSigningCertificate(System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(signing, auth["CertificatePassword"]))
                .AddEncryptionCertificate(System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadPkcs12FromFile(encryption, auth["CertificatePassword"]));
        }
        else if (builder.Configuration["DataProtection:KeysFolder"] is { Length: > 0 } certificateFolder)
        {
            // No certificates from the host: made once and kept in the keys volume, so a restart does not sign everyone out.
            options.AddSigningCertificate(Gamma.Erp.Api.Auth.HostCertificates.LoadOrCreate(certificateFolder, "signing",
                    System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.DigitalSignature))
                .AddEncryptionCertificate(Gamma.Erp.Api.Auth.HostCertificates.LoadOrCreate(certificateFolder, "encryption",
                    System.Security.Cryptography.X509Certificates.X509KeyUsageFlags.KeyEncipherment));
        }
        else
        {
            Console.WriteLine("No sign-in certificates (Auth:SigningCertificate) and no keys folder (DataProtection:KeysFolder): the sign-in keys live only "
                + "as long as this process, so every restart signs everyone out.");
            options.AddEphemeralEncryptionKey().AddEphemeralSigningKey();
        }

        // HTTPS is required unless the host says otherwise (Auth:RequireHttps false: behind a proxy that ends TLS, or a local test).
        var aspnet = options.UseAspNetCore().EnableAuthorizationEndpointPassthrough().EnableEndSessionEndpointPassthrough();
        if (builder.Environment.IsDevelopment() || !auth.GetValue("RequireHttps", true))
        {
            aspnet.DisableTransportSecurityRequirement();
        }
    })
    .AddValidation(options =>
    {
        options.UseLocalServer();
        options.UseAspNetCore();
    });
builder.Services.AddOpenApi(options =>
{
// The API writes numbers as numbers; it only also reads them from text. Describe what it writes, so generated clients get plain numbers.
options.AddSchemaTransformer((schema, _, _) =>
{
    const Microsoft.OpenApi.JsonSchemaType numeric = Microsoft.OpenApi.JsonSchemaType.Integer | Microsoft.OpenApi.JsonSchemaType.Number;
    if (schema.Type is { } type && (type & numeric) != 0 && (type & Microsoft.OpenApi.JsonSchemaType.String) != 0)
    {
        schema.Type = type & ~Microsoft.OpenApi.JsonSchemaType.String;
        schema.Pattern = null;
    }

    return Task.CompletedTask;
});
options.AddDocumentTransformer((document, _, _) =>
{
    // The sign-in, so the API reference (Scalar) and other tools can get a token: OpenID Connect, authorization code + PKCE.
    document.Components ??= new Microsoft.OpenApi.OpenApiComponents();
    document.Components.SecuritySchemes ??= new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();
    document.Components.SecuritySchemes[ApiReference.Scheme] = new Microsoft.OpenApi.OpenApiSecurityScheme
    {
        Type = Microsoft.OpenApi.SecuritySchemeType.OAuth2,
        Description = "Sign in with your Gamma ERP user (OpenID Connect, authorization code + PKCE).",
        Flows = new Microsoft.OpenApi.OpenApiOAuthFlows
        {
            AuthorizationCode = new Microsoft.OpenApi.OpenApiOAuthFlow
            {
                AuthorizationUrl = new Uri("/connect/authorize", UriKind.Relative), TokenUrl = new Uri("/connect/token", UriKind.Relative),
                Scopes = new Dictionary<string, string> { [Scopes.OpenId] = "Sign in", [Scopes.OfflineAccess] = "Stay signed in (refresh token)" },
            },
        },
    };
    document.Security = [new Microsoft.OpenApi.OpenApiSecurityRequirement { [new Microsoft.OpenApi.OpenApiSecuritySchemeReference(ApiReference.Scheme, document)] = [] }];
    return Task.CompletedTask;
});
});
// Tries from one network address (Auth:SignInLimitPerMinute): on top of the lock on a user, which one address trying many names never reaches.
var signInLimit = builder.Configuration.GetValue("Auth:SignInLimitPerMinute", 10);
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy(AuthEndpoints.SignInLimit, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = signInLimit, Window = TimeSpan.FromMinutes(1) }));
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (rejected, ct) =>
    {
        rejected.HttpContext.Response.ContentType = "text/html";
        await rejected.HttpContext.Response.WriteAsync(AuthEndpoints.TooManyTries, ct);
    };
});
builder.Services.AddSingleton<Gamma.Erp.Api.Setup.SchemaHealthCheck>();
builder.Services.AddSingleton<Gamma.Erp.Api.Setup.DatabaseMigrations>();
builder.Services.AddScoped<Gamma.Erp.Api.Setup.PackUpdateService>();
builder.AddGammaObservability();
builder.Services.AddProblemDetails();

builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    // Behind the host's reverse proxy: the original scheme and client address. Only when the host turns it on (ForwardedHeaders:Enabled),
    // and only where the proxy is the API's only way in: otherwise anyone could claim HTTPS.
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    // Who may name the client: only the proxy in front, one hop. By default the private networks and this machine (the screens' container on the
    // compose network, a proxy on the host); a host whose proxy comes from elsewhere names its networks (ForwardedHeaders:KnownNetworks, e.g.
    // 0.0.0.0/0 on Google Cloud Run, where the platform's front end is the only way in). Anyone else's X-Forwarded-For is ignored, so the
    // sign-in limit per address cannot be dodged by naming another address.
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
    options.ForwardLimit = 1;
    var networks = builder.Configuration.GetSection("ForwardedHeaders:KnownNetworks").Get<string[]>() is { Length: > 0 } named
        ? named
        : ["127.0.0.0/8", "::1/128", "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "fc00::/7", "fe80::/10"];
    foreach (var network in networks)
    {
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
    }
});

builder.AddGammaMcp();

// How long a posting waits for another posting of the same products or partners before it is refused as busy (PostingLocks.WaitLimit).
var waitSeconds = builder.Configuration.GetValue("Posting:WaitSeconds", 10);
if (waitSeconds is < 1 or > 300)
{
    throw new InvalidOperationException("Posting:WaitSeconds is 1 to 300.");
}

Gamma.Erp.Services.Posting.PostingLocks.WaitLimit = TimeSpan.FromSeconds(waitSeconds);

var app = builder.Build();
if (app.Configuration.GetValue("ForwardedHeaders:Enabled", false))
{
    app.UseForwardedHeaders();
}

app.UseGammaObservability();
app.UseMiddleware<ErrorMiddleware>();
// While database migrations are missing the screens' API is closed; the MCP's database tools (and sign-in, health) still answer.
app.Use(Gamma.Erp.Api.Setup.DatabaseMigrationsGate.MiddlewareAsync);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<RequestContextMiddleware>();
// Fiskalizimi: documents posted by routes outside the API group (a paid payment link, the MCP tools) are reported after the request.
app.Use(FiscalFlush.MiddlewareAsync);
app.MapOpenApi();
if (app.Environment.IsDevelopment())
{
    app.MapApiReference();
}
app.MapGammaHealth();
app.MapAuth();
app.MapApi();
Gamma.Erp.Api.Banking.PaymentLinkPages.Map(app);
app.MapGammaMcp();

// Every route and every MCP tool names its rights rule (screen, report, administrator, or where the service checks): refuse to start otherwise.
Gamma.Erp.Api.Rights.CheckEveryRoute(app);
Gamma.Erp.Api.Rights.CheckEveryTool(typeof(Program).Assembly);

// After an update: does the database match the code (the entrypoint runs this before the API starts)?
if (args.FirstOrDefault() == Gamma.Erp.Api.Setup.SchemaCheckCommand.Name)
{
    await using var check = app.Services.CreateAsyncScope();
    return await Gamma.Erp.Api.Setup.SchemaCheckCommand.RunAsync(check.ServiceProvider.GetRequiredService<ErpDbContext>(), args, Console.Out, CancellationToken.None);
}

// The sign-in tables are this host's own; the business schema is migrated by its own migrations (the dev seed or the deployment).
// Writing the OpenAPI document starts the app without a database, so it skips this.
if (!describingOnly)
{
await using var scope = app.Services.CreateAsyncScope();
    // Only when something is missing: the runtime login (ERP_APP_USER) reads the history but owns no table; the owner's start steps migrate first.
    var auth = scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database;
    if ((await auth.GetPendingMigrationsAsync()).Any())
    {
        await auth.MigrateAsync();
    }

    await RegisterClientsAsync(scope.ServiceProvider, app.Configuration);
}

if (args.FirstOrDefault() == Gamma.Erp.Api.Setup.RuntimeLoginCommand.Name)
{
    await using var command = app.Services.CreateAsyncScope();
    return await Gamma.Erp.Api.Setup.RuntimeLoginCommand.RunAsync(command.ServiceProvider.GetRequiredService<ErpDbContext>(), args,
        Environment.GetEnvironmentVariable(Gamma.Erp.Api.Setup.RuntimeLoginCommand.UserSetting),
        Environment.GetEnvironmentVariable(Gamma.Erp.Api.Setup.RuntimeLoginCommand.PasswordSetting), Console.Out, CancellationToken.None);
}

if (args.FirstOrDefault() == Gamma.Erp.Api.Setup.CreateCompanyCommand.Name)
{
    await using var command = app.Services.CreateAsyncScope();
    return await Gamma.Erp.Api.Setup.CreateCompanyCommand.RunAsync(command.ServiceProvider.GetRequiredService<Gamma.Erp.Api.Setup.SetupService>(),
        command.ServiceProvider.GetRequiredService<ErpDbContext>(), args,
        Environment.GetEnvironmentVariable(Gamma.Erp.Api.Setup.CreateCompanyCommand.PasswordSetting), Console.Out, CancellationToken.None);
}

if (args.FirstOrDefault() == Gamma.Erp.Api.Setup.PackUpdateCommand.Name)
{
    await using var command = app.Services.CreateAsyncScope();
    return await Gamma.Erp.Api.Setup.PackUpdateCommand.RunAsync(command.ServiceProvider.GetRequiredService<ErpDbContext>(), args, Console.Out, CancellationToken.None);
}

// Missing database migrations (a server that does not migrate when it starts): the ERP starts limited to the administrator's database tools.
if (!describingOnly)
{
    var missing = await app.Services.GetRequiredService<Gamma.Erp.Api.Setup.DatabaseMigrations>().CheckAtStartAsync(CancellationToken.None);
    if (missing.Count > 0)
    {
        Console.WriteLine($"Database migrations missing ({missing.Count}): {string.Join(", ", missing)}. The ERP answers only the database tools until they run "
            + "(MCP apply_migrations where MCP_MIGRATIONS=true, or restart with MIGRATE_ON_START=true).");
    }
}

await app.RunAsync();
return 0;

// The screens' client (public, code + PKCE), with the redirect addresses from configuration (Auth:RedirectUris).
static async Task RegisterClientsAsync(IServiceProvider services, IConfiguration configuration)
{
    var manager = services.GetRequiredService<IOpenIddictApplicationManager>();
    const string clientId = "gamma-erp-web";
    var redirects = configuration.GetSection("Auth:RedirectUris").Get<string[]>() ?? [];
    var descriptor = new OpenIddictApplicationDescriptor
    {
        ClientId = clientId, ClientType = ClientTypes.Public, DisplayName = "Gamma ERP",
        Permissions =
        {
            Permissions.Endpoints.Authorization, Permissions.Endpoints.Token, Permissions.Endpoints.EndSession,
            Permissions.GrantTypes.AuthorizationCode, Permissions.GrantTypes.RefreshToken, Permissions.ResponseTypes.Code,
            Permissions.Scopes.Profile, Permissions.Prefixes.Scope + Scopes.OfflineAccess,
        },
        Requirements = { Requirements.Features.ProofKeyForCodeExchange },
    };
    foreach (var uri in redirects)
    {
        descriptor.RedirectUris.Add(new Uri(uri));
        descriptor.PostLogoutRedirectUris.Add(new Uri(uri));
    }

    if (await manager.FindByClientIdAsync(clientId) is { } existing)
    {
        await manager.UpdateAsync(existing, descriptor);
    }
    else
    {
        await manager.CreateAsync(descriptor);
    }
}

/// <summary>The host, for the API tests (WebApplicationFactory).</summary>
public partial class Program;
