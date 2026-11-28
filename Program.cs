using ClearwaterERP.Api.Authorization;
using ClearwaterERP.Api.Data;
using ClearwaterERP.Api.Infrastructure;
using ClearwaterERP.Api.Middleware;
using System.Text.Json.Serialization;
using ClearwaterERP.Api.Services;
using ClearwaterERP.Api.Services.Inventory;
using ClearwaterERP.Api.Services.Parties;
using ClearwaterERP.Api.Services.Admin;
using ClearwaterERP.Api.Services.Subscriptions;
using ClearwaterERP.Api.Services.Purchasing;
using ClearwaterERP.Api.Services.Sales;
using ClearwaterERP.Api.Services.Manufacturing;
using ClearwaterERP.Api.Services.Cheques;
using ClearwaterERP.Api.Services.Payroll;
using FluentValidation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

// ---------- Database ----------
builder.Services.AddDbContext<AppDbContext>(options => options
    .UseNpgsql(builder.Configuration.GetConnectionString("Default")
               ?? throw new InvalidOperationException("Connection string 'Default' is missing."))
    .UseSnakeCaseNamingConvention());

// ---------- Auth ----------
var jwtSection = builder.Configuration.GetSection(JwtOptions.Section);
builder.Services.AddOptions<JwtOptions>()
    .Bind(jwtSection)
    .Validate(o => o.Key.Length >= 32, "Jwt:Key must be at least 32 characters.")
    .ValidateOnStart();
var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names as issued ("sub", "tenant_id", ...)
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.SigningKey,
            NameClaimType = "name",
            ClockSkew = TimeSpan.FromMinutes(1),
        };
        options.Events = new JwtBearerEvents { OnTokenValidated = JwtEvents.OnTokenValidated };
    });

builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddAuthorization(options =>
    options.AddPolicy(AccessClaims.PlatformAdminPolicy, policy => policy
        .RequireAuthenticatedUser()
        .RequireClaim(AccessClaims.PlatformAdmin, "true")));

// ---------- App services ----------
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<TokenService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<RoleService>();
builder.Services.AddScoped<TenantService>();

// Subscriptions & platform admin
builder.Services.Configure<RegistrationOptions>(builder.Configuration.GetSection(RegistrationOptions.Section));
builder.Services.Configure<PlatformOptions>(builder.Configuration.GetSection(PlatformOptions.Section));
builder.Services.AddScoped<PlanLimitService>();
builder.Services.AddScoped<PlatformAdminService>();

// Inventory
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<AverageCostService>();
builder.Services.AddScoped<StockDocumentService>();
builder.Services.AddScoped<StockReportService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<WarehouseService>();
builder.Services.AddScoped<CatalogService>();

// Customers & suppliers
builder.Services.AddScoped<NumberingService>();
builder.Services.AddScoped<PartyLedgerService>();
builder.Services.AddScoped<PartyService>();
builder.Services.AddScoped<PaymentService>();

// Purchasing
builder.Services.AddScoped<PurchaseSupport>();
builder.Services.AddScoped<PurchaseBillService>();
builder.Services.AddScoped<PurchaseOrderService>();
builder.Services.AddScoped<PurchaseReturnService>();

// Sales
builder.Services.AddScoped<SalesSupport>();
builder.Services.AddScoped<SalesOrderService>();
builder.Services.AddScoped<DeliveryChallanService>();
builder.Services.AddScoped<SalesInvoiceService>();
builder.Services.AddScoped<SalesReturnService>();

// Manufacturing (Pro)
builder.Services.AddScoped<BillOfMaterialsService>();
builder.Services.AddScoped<ProductionOrderService>();
builder.Services.AddScoped<ManufacturingReportService>();

// Cheques (Pro)
builder.Services.AddScoped<ChequeService>();

// Payroll (Pro)
builder.Services.AddScoped<EmployeeService>();
builder.Services.AddScoped<EmployeeLoanService>();
builder.Services.AddScoped<PayRunService>();

// ---------- API plumbing ----------
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>())
    // Enums travel as readable strings ("Stock", "TransferIn") instead of numbers.
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "ClearwaterERP API v1");
        options.EnablePersistAuthorization(); // keep the pasted token across page reloads
    });
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<AccessGateMiddleware>(); // password-change-pending and expired-subscription rules

app.MapControllers();

await AdminBootstrap.EnsureAdminAsync(app.Services);

app.Run();
