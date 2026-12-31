using Microsoft.AspNetCore.HttpOverrides;
using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Brasil57.Domain;
using Brasil57.Application;
using Brasil57.Api;
using Brasil57.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using System.Threading.RateLimiting;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 64 * 1024);
var keyPath = builder.Configuration["DataProtection:KeyPath"] ?? Path.Combine(builder.Environment.ContentRootPath, ".keys");
Directory.CreateDirectory(keyPath);
builder.Services.AddDataProtection().SetApplicationName("Brasil57").PersistKeysToFileSystem(new DirectoryInfo(keyPath));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(new AdminOwner(builder.Configuration["Admin:OwnerEmail"] ?? "rodrigotabaldi01@gmail.com"));
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddDbContext<StoreDbContext>(options => options.UseNpgsql(builder.Configuration.GetConnectionString("Default"), npgsql => npgsql.CommandTimeout(15)));
builder.Services.AddSingleton<CatalogReplicaBackoff>();
builder.Services.AddScoped<CatalogReadRouter>();
var redisHost = builder.Configuration["Redis:Host"];
if (string.IsNullOrWhiteSpace(redisHost)) builder.Services.AddDistributedMemoryCache(options => options.SizeLimit = 32 * 1024 * 1024);
else builder.Services.AddStackExchangeRedisCache(options => {
    var configuration = new ConfigurationOptions { Password = builder.Configuration["Redis:Password"], AbortOnConnectFail = false, ConnectTimeout = 1000, SyncTimeout = 1000 };
    configuration.EndPoints.Add(redisHost, builder.Configuration.GetValue("Redis:Port", 6379));
    options.ConfigurationOptions = configuration;
});
builder.Services.AddScoped<CatalogTaxonomyCache>();
// Future gateway selection is explicit; neither adapter can charge until implemented.
switch (builder.Configuration["Payment:Gateway"]?.ToLowerInvariant())
{
    case "stripe": builder.Services.AddScoped<IPaymentGateway, StripePaymentGateway>(); builder.Services.AddScoped<PaymentService>(); break;
    case "abacatepay": builder.Services.AddScoped<IPaymentGateway, AbacatePayPaymentGateway>(); builder.Services.AddScoped<PaymentService>(); break;
    case null or "": break;
    default: throw new InvalidOperationException("Gateway de pagamento desconhecido.");
}
builder.Services.AddSingleton(new PaymentNotificationQueue(builder.Configuration["RabbitMq:Host"], builder.Configuration["RabbitMq:Password"]));
builder.Services.AddIdentityCore<StoreUser>(options => { options.Password.RequiredLength = 12; options.Lockout.MaxFailedAccessAttempts = 5; options.User.RequireUniqueEmail = true; }).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<StoreDbContext>().AddSignInManager().AddDefaultTokenProviders();
builder.Services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = TimeSpan.FromHours(1));
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();
builder.Services.ConfigureApplicationCookie(options => { options.Cookie.HttpOnly = true; options.Cookie.SameSite = SameSiteMode.Strict; options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always; options.ExpireTimeSpan = TimeSpan.FromHours(8); options.SlidingExpiration = true; options.Events.OnValidatePrincipal = async context => {
    var mfa = context.Principal?.HasClaim("admin_mfa", "true") == true;
    var setup = context.Principal?.HasClaim("admin_setup", "true") == true;
    await SecurityStampValidator.ValidatePrincipalAsync(context);
    if (context.Principal?.Identity is System.Security.Claims.ClaimsIdentity identity) {
        if (mfa && !context.Principal.HasClaim("admin_mfa", "true")) { identity.AddClaim(new System.Security.Claims.Claim("admin_mfa", "true")); context.ShouldRenew = true; }
        if (setup && !context.Principal.HasClaim("admin_setup", "true")) { identity.AddClaim(new System.Security.Claims.Claim("admin_setup", "true")); context.ShouldRenew = true; }
    }
}; options.Events.OnRedirectToLogin = context => { context.Response.StatusCode = 401; return Task.CompletedTask; }; options.Events.OnRedirectToAccessDenied = context => { context.Response.StatusCode = 403; return Task.CompletedTask; }; });
builder.Services.AddAuthorization();
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);
var shippingToken = builder.Configuration["Shipping:Token"];
var shippingOriginCep = builder.Configuration["Shipping:OriginCep"];
var shippingUserAgent = builder.Configuration["Shipping:UserAgent"];
var shippingEnvironment = builder.Configuration["Shipping:Environment"];
if (!string.IsNullOrWhiteSpace(shippingToken) && shippingOriginCep is { Length: 8 } && shippingOriginCep.All(char.IsDigit) && !string.IsNullOrWhiteSpace(shippingUserAgent) && shippingEnvironment is "sandbox" or "production")
{
    builder.Services.AddHttpClient("shipping", client => client.Timeout = TimeSpan.FromSeconds(10));
    builder.Services.AddTransient<IShippingProvider>(sp => new MelhorEnvioShippingProvider(sp.GetRequiredService<IHttpClientFactory>().CreateClient("shipping"), shippingToken, shippingOriginCep, shippingUserAgent, shippingEnvironment == "sandbox"));
}
var webhookEnabled = builder.Configuration.GetValue<bool>("Payment:EnableWebhook");
if (webhookEnabled)
{
    var accessToken = builder.Configuration["Payment:AccessToken"];
    var webhookSecret = builder.Configuration["Payment:WebhookSecret"];
    if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(webhookSecret) ||
        !Uri.TryCreate(builder.Configuration["Payment:SiteUrl"], UriKind.Absolute, out var siteUrl) || siteUrl.Scheme != Uri.UriSchemeHttps)
        throw new InvalidOperationException("Configuração de webhook de pagamento incompleta.");
    builder.Services.AddHttpClient("payment", client => client.Timeout = TimeSpan.FromSeconds(10));
    builder.Services.AddTransient<IPaymentProvider>(sp => new MercadoPagoPaymentProvider(sp.GetRequiredService<IHttpClientFactory>().CreateClient("payment"), accessToken, webhookSecret, siteUrl));
}
var forwardLimit = Math.Clamp(builder.Configuration.GetValue("ForwardedHeaders:ForwardLimit", 2), 1, 10);
builder.Services.Configure<ForwardedHeadersOptions>(options => {
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    options.ForwardLimit = forwardLimit;
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("10.0.0.0"), 8));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("172.16.0.0"), 12));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("192.168.0.0"), 16));
    options.KnownIPNetworks.Add(new System.Net.IPNetwork(IPAddress.Parse("fc00::"), 7));
});
var internalToken = builder.Configuration["InternalRequests:Token"];
var internalTokenBytes = string.IsNullOrWhiteSpace(internalToken) ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(internalToken);
var internalPermitLimit = Math.Clamp(builder.Configuration.GetValue("InternalRequests:PermitLimit", 1200), 120, 120000);
builder.Services.AddRateLimiter(options => {
    options.RejectionStatusCode = 429;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context => {
        var value = context.Request.Headers["X-Brasil57-Internal"];
        var supplied = value.Count == 1 ? Encoding.UTF8.GetBytes(value.ToString()) : Array.Empty<byte>();
        var isInternal = internalTokenBytes.Length >= 32 && supplied.Length == internalTokenBytes.Length && CryptographicOperations.FixedTimeEquals(supplied, internalTokenBytes);
        var partition = isInternal ? "internal" : $"external:{context.Connection.RemoteIpAddress?.ToString() ?? "unknown"}";
        return RateLimitPartition.GetFixedWindowLimiter(partition, _ => new FixedWindowRateLimiterOptions { PermitLimit = isInternal ? internalPermitLimit : 120, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 });
    });
});
builder.Services.AddRateLimiter(options => options.AddPolicy("account", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
builder.Services.AddRateLimiter(options => options.AddPolicy("addresses", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));
var app = builder.Build();
if (args.Contains("--migrate", StringComparer.Ordinal))
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<StoreDbContext>();
    db.Database.SetCommandTimeout(TimeSpan.FromMinutes(2));
    await db.Database.MigrateAsync();
    await CatalogSeed.EnsureDepartmentsAsync(db);
    await CatalogSeed.EnsureProductsAsync(db);
    await PartTypeSeed.EnsureAsync(db);
    await BootstrapAdmin(scope.ServiceProvider, app.Configuration);
    return;
}
app.UseForwardedHeaders();
app.UseExceptionHandler(new ExceptionHandlerOptions { StatusCodeSelector = exception => exception is BadHttpRequestException badRequest ? badRequest.StatusCode : StatusCodes.Status500InternalServerError });
app.Use(async (context, next) => {
    if (context.Request.Path.StartsWithSegments("/api/v1/products") || context.Request.Path.StartsWithSegments("/api/v1/account") || context.Request.Path.StartsWithSegments("/api/v1/admin") || context.Request.Path.StartsWithSegments("/api/v1/cart") || context.Request.Path.StartsWithSegments("/api/v1/orders") || context.Request.Path.Value?.Contains("/purchase-requests", StringComparison.Ordinal) == true)
        context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (StoreDbContext db, CancellationToken ct) => {
    try { return await db.Database.CanConnectAsync(ct) && !((await db.Database.GetPendingMigrationsAsync(ct)).Any()) ? Results.Ok(new { status = "ready" }) : Results.StatusCode(503); }
    catch (Exception) when (!ct.IsCancellationRequested) { return Results.StatusCode(503); }
});
app.MapAdmin();
app.MapCustomers(app.Configuration);
var api = app.MapGroup("/api/v1");
api.MapGet("/catalog-items", async Task<IResult> (StoreDbContext primary, CatalogReadRouter router, CatalogTaxonomyCache cache, string? q, string? group, string? category, string? brand, string? make, string? vehicleType, string? side, string? sort, int? page, string? cursor, CancellationToken ct) => {
    var effectiveGroup = !string.IsNullOrWhiteSpace(group) ? group : category;
    if (q?.Length is > 120 || effectiveGroup?.Length is > 120 || brand?.Length is > 140 || make?.Length is > 80 || cursor?.Length is > 512) return Results.BadRequest();
    if (vehicleType is not (null or "carro" or "moto" or "caminhao")) return Results.BadRequest();
    if (side is not (null or "" or "direito" or "esquerdo" or "kit")) return Results.BadRequest();
    string? cursorName = null;
    string? cursorSku = null;
    if (!string.IsNullOrWhiteSpace(cursor))
    {
        try
        {
            var decoded = Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(cursor));
            if (sort == "sku") cursorSku = decoded;
            else
            {
                var sep = decoded.IndexOf('\0');
                if (sep <= 0) return Results.BadRequest();
                cursorName = decoded[..sep];
                cursorSku = decoded[(sep + 1)..];
            }
            if (string.IsNullOrEmpty(cursorSku)) return Results.BadRequest();
        }
        catch (FormatException) { return Results.BadRequest(); }
    }
    var currentPage = Math.Clamp(page ?? 1, 1, 10000);
    async Task<CatalogDiscoveryPage> ReadCatalog(StoreDbContext db) {
    var query = db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5));
    if (!string.IsNullOrWhiteSpace(q)) { var term = q.Trim(); var pattern = CatalogQueries.ContainsPattern(term); query = query.Where(x => EF.Functions.ToTsVector("portuguese", x.Name + " " + x.Sku + " " + (x.ManufacturerCode ?? "") + " " + (x.VehicleMake ?? "") + " " + (x.ShortDescription ?? "") + " " + (x.Description ?? "")).Matches(EF.Functions.PlainToTsQuery("portuguese", term)) || EF.Functions.ILike(x.Name, pattern, "\\") || EF.Functions.ILike(x.Sku, pattern, "\\") || EF.Functions.ILike(x.Brand.Name, pattern, "\\") || (x.VehicleMake != null && EF.Functions.ILike(x.VehicleMake, pattern, "\\")) || (x.ManufacturerCode != null && EF.Functions.ILike(x.ManufacturerCode, pattern, "\\"))); }
    if (effectiveGroup == "suspensao-e-direcao") query = query.Where(x => x.Category.Slug == effectiveGroup || x.Category.Slug == "suspensao" || x.Category.Slug == "direcao" || (x.Category.Parent != null && (x.Category.Parent.Slug == effectiveGroup || x.Category.Parent.Slug == "suspensao" || x.Category.Parent.Slug == "direcao")));
    else if (effectiveGroup == "pneus-e-rodas") query = query.Where(x => x.Category.Slug == effectiveGroup || x.Category.Slug == "pneus" || (x.Category.Parent != null && (x.Category.Parent.Slug == effectiveGroup || x.Category.Parent.Slug == "pneus")));
    else if (!string.IsNullOrWhiteSpace(effectiveGroup)) query = query.Where(x => x.Category.Slug == effectiveGroup || (x.Category.Parent != null && x.Category.Parent.Slug == effectiveGroup));
    if (!string.IsNullOrWhiteSpace(brand)) query = query.Where(x => x.Brand.Slug == brand);
    if (!string.IsNullOrWhiteSpace(make)) query = query.Where(x => x.VehicleMakeSlug == make);
    if (side == "direito") query = query.Where(x => EF.Functions.ILike(x.Name, "%Lado Direito%", "\\") || EF.Functions.ILike(x.Name, "%Direita%", "\\"));
    else if (side == "esquerdo") query = query.Where(x => EF.Functions.ILike(x.Name, "%Lado Esquerdo%", "\\") || EF.Functions.ILike(x.Name, "%Esquerda%", "\\"));
    else if (side == "kit") query = query.Where(x => EF.Functions.ILike(x.Name, "%Kit%", "\\") || EF.Functions.ILike(x.Name, "%Par %", "\\"));
    if (vehicleType is not null) query = query.Where(x => x.CompatibilitySourceReference != null && x.CompatibilitySourceReference.Trim().Length >= 5 && x.VehicleFamilies.Contains(vehicleType));
    var ordered = sort == "sku" ? query.OrderBy(x => x.Sku) : query.OrderBy(x => x.Name).ThenBy(x => x.Sku);
    if (cursorSku is not null)
    {
        var keyset = sort == "sku"
            ? ordered.Where(x => string.Compare(x.Sku, cursorSku) > 0)
            : ordered.Where(x => string.Compare(x.Name, cursorName!) > 0 || (x.Name == cursorName && string.Compare(x.Sku, cursorSku) > 0));
        var rows = await keyset.Take(25).Select(x => new { Item = new CatalogDiscoveryItem(x.Id, x.Name, x.Slug, x.Category.Parent != null ? x.Category.Parent.Name : x.Category.Name, x.Category.Parent != null ? x.Category.Parent.Slug : x.Category.Slug, x.Category.Name, x.Category.Slug, x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(), x.Brand.Name), x.Sku }).ToListAsync(ct);
        var hasMore = rows.Count > 24;
        var pageRows = hasMore ? rows.Take(24).ToList() : rows;
        var next = hasMore ? Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(sort == "sku" ? pageRows[^1].Sku : $"{pageRows[^1].Item.Name}\0{pageRows[^1].Sku}")) : null;
        return new CatalogDiscoveryPage(pageRows.Select(r => r.Item).ToList(), -1, currentPage, 24, vehicleType, next);
    }
    if (currentPage == 1)
    {
        var rows = await ordered.Take(25).Select(x => new { Item = new CatalogDiscoveryItem(x.Id, x.Name, x.Slug, x.Category.Parent != null ? x.Category.Parent.Name : x.Category.Name, x.Category.Parent != null ? x.Category.Parent.Slug : x.Category.Slug, x.Category.Name, x.Category.Slug, x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(), x.Brand.Name), x.Sku }).ToListAsync(ct);
        var hasMore = rows.Count > 24;
        var pageRows = hasMore ? rows.Take(24).ToList() : rows;
        var totalPage1 = hasMore ? await query.CountAsync(ct) : pageRows.Count;
        var next = hasMore ? Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(sort == "sku" ? pageRows[^1].Sku : $"{pageRows[^1].Item.Name}\0{pageRows[^1].Sku}")) : null;
        return new CatalogDiscoveryPage(pageRows.Select(r => r.Item).ToList(), totalPage1, 1, 24, vehicleType, next);
    }
    var total = await query.CountAsync(ct);
    if ((currentPage - 1) * 24 >= total) return new CatalogDiscoveryPage([], total, currentPage, 24, vehicleType);
    var pagedRows = await ordered.Skip((currentPage - 1) * 24).Take(24).Select(x => new { Item = new CatalogDiscoveryItem(x.Id, x.Name, x.Slug, x.Category.Parent != null ? x.Category.Parent.Name : x.Category.Name, x.Category.Parent != null ? x.Category.Parent.Slug : x.Category.Slug, x.Category.Name, x.Category.Slug, x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(), x.Brand.Name), x.Sku }).ToListAsync(ct);
    var nextPaged = currentPage * 24 < total && pagedRows.Count > 0 ? Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(sort == "sku" ? pagedRows[^1].Sku : $"{pagedRows[^1].Item.Name}\0{pagedRows[^1].Sku}")) : null;
    return new CatalogDiscoveryPage(pagedRows.Select(r => r.Item).ToList(), total, currentPage, 24, vehicleType, nextPaged);
    }
    // Compatibility claims require current verified data.
    if (vehicleType is not null) return Results.Ok(await ReadCatalog(primary));
    // Evita poluir Redis/RAM com buscas textuais arbitrárias, cursor ou paginação profunda de baixa reutilização.
    if (!string.IsNullOrWhiteSpace(q) || !string.IsNullOrWhiteSpace(cursor) || currentPage > 20) return Results.Ok(await router.ReadAsync(ReadCatalog, ct));
    var cacheKey = CatalogTaxonomyCache.DiscoveryPageKey(null, effectiveGroup, brand, make, currentPage, side, sort);
    return Results.Ok(await cache.GetOrLoadAsync(cacheKey, () => router.ReadAsync(ReadCatalog, ct), ct, TimeSpan.FromSeconds(5)));
});
api.MapGet("/catalog-items/groups", async (CatalogReadRouter router, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.DiscoveryGroupsKey, () => router.ReadAsync(async db => await db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5)).GroupBy(x => new { Name = x.Category.Parent != null ? x.Category.Parent.Name : x.Category.Name, Slug = x.Category.Parent != null ? x.Category.Parent.Slug : x.Category.Slug }).OrderBy(x => x.Key.Name).Select(x => new CatalogGroupOption(x.Key.Name, x.Key.Slug, x.Count())).ToListAsync(ct), ct), ct, TimeSpan.FromSeconds(5)));
api.MapGet("/catalog-items/categories", async (CatalogReadRouter router, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.DiscoveryCategoriesKey, () => router.ReadAsync(async db => await db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5) && x.Category.ParentId != null).GroupBy(x => new { x.Category.Name, x.Category.Slug, GroupSlug = x.Category.Parent!.Slug }).OrderBy(x => x.Key.Name).Select(x => new CatalogCategoryOption(x.Key.Name, x.Key.Slug, x.Key.GroupSlug, x.Count())).ToListAsync(ct), ct), ct, TimeSpan.FromSeconds(5)));
api.MapGet("/catalog-items/brands", async (CatalogReadRouter router, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.DiscoveryBrandsKey, () => router.ReadAsync(async db => await db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5) && x.Brand.Slug != "marca-a-confirmar").GroupBy(x => new { x.Brand.Name, x.Brand.Slug }).OrderBy(x => x.Key.Name).Select(x => new CatalogGroupOption(x.Key.Name, x.Key.Slug, x.Count())).ToListAsync(ct), ct), ct, TimeSpan.FromSeconds(5)));
api.MapGet("/catalog-items/makes", async (CatalogReadRouter router, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.DiscoveryMakesKey, () => router.ReadAsync(async db => await db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5) && x.VehicleMake != null && x.VehicleMakeSlug != null).GroupBy(x => new { Name = x.VehicleMake!, Slug = x.VehicleMakeSlug! }).OrderBy(x => x.Key.Name).Select(x => new CatalogGroupOption(x.Key.Name, x.Key.Slug, x.Count())).ToListAsync(ct), ct), ct, TimeSpan.FromSeconds(5)));
api.MapGet("/catalog-items/{slug}", async (string slug, StoreDbContext db, CancellationToken ct) => await db.Products.AsNoTracking().Where(x => x.CatalogVisible && !x.Inactive && x.Sku.StartsWith("57BR-") && (!x.Published || x.Price <= 0 || x.PriceSourceReference == null || x.PriceSourceReference.Trim().Length < 5) && x.Slug == slug).Select(x => new { x.Id, x.Name, x.Slug, Group = x.Category.Parent != null ? x.Category.Parent.Name : x.Category.Name, GroupSlug = x.Category.Parent != null ? x.Category.Parent.Slug : x.Category.Slug, Category = x.Category.Name, CategorySlug = x.Category.Slug, ImageUrl = x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault(), x.Sku, x.ManufacturerCode, Brand = x.Brand.Name, x.VehicleMake, x.VehicleMakeSlug, x.ShortDescription, x.Description }).FirstOrDefaultAsync(ct) is { } item ? Results.Ok(item) : Results.NotFound());
api.MapPost("/products/{productId:guid}/purchase-requests", async (Guid productId, HttpContext context, ProductPurchaseRequestInput input, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    static bool Valid(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max && !value.Any(char.IsControl);
    var cep = input.Cep?.Replace("-", "").Trim();
    if (input.Quantity is < 1 or > 99 || cep is not { Length: 8 } || !cep.All(char.IsAsciiDigit) ||
        !Valid(input.Street, 200) || !Valid(input.Number, 30) || !Valid(input.Neighborhood, 100) || !Valid(input.City, 100) ||
        input.State is null || input.State.Trim().Length != 2 || !input.State.Trim().All(char.IsAsciiLetter) ||
        (input.Complement is not null && input.Complement.Length > 0 && !Valid(input.Complement, 100)))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["address"] = ["Informe quantidade e endereço válidos."] });
    if (!await db.Products.AnyAsync(x => x.Id == productId && !x.Inactive && (x.Published || x.CatalogVisible), ct)) return Results.NotFound();
    var request = new ProductPurchaseRequest { UserId = userId.Value, ProductId = productId, Quantity = input.Quantity, Cep = cep,
        Street = input.Street!.Trim(), Number = input.Number!.Trim(), Complement = string.IsNullOrWhiteSpace(input.Complement) ? null : input.Complement.Trim(),
        Neighborhood = input.Neighborhood!.Trim(), City = input.City!.Trim(), State = input.State.Trim().ToUpperInvariant() };
    db.ProductPurchaseRequests.Add(request);
    await db.SaveChangesAsync(ct);
    return Results.Accepted(value: new { request.Id, message = "Solicitação registrada; preço e disponibilidade serão confirmados antes da compra." });
}).RequireAuthorization().RequireRateLimiting("account");
api.MapPost("/visits", async (HttpContext context, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    var day = DateOnly.FromDateTime(DateTime.UtcNow);
    await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"DailyVisits\" (\"Day\", \"Count\") VALUES ({day}, 1) ON CONFLICT (\"Day\") DO UPDATE SET \"Count\" = \"DailyVisits\".\"Count\" + 1", ct);
    return Results.NoContent();
});
api.MapGet("/part-types", async Task<IResult> (StoreDbContext db, string? q, string? group, int? page, CancellationToken ct) => {
    if (q?.Length is > 120 || group?.Length is > 120) return Results.BadRequest();
    var currentPage = Math.Clamp(page ?? 1, 1, 10000);
    var query = db.PartTypes.AsNoTracking().AsQueryable();
    if (!string.IsNullOrWhiteSpace(q))
    {
        var term = q.Trim();
        var pattern = CatalogQueries.ContainsPattern(term);
        var normalized = PartTypeSeed.Slug(term);
        query = query.Where(x => EF.Functions.ToTsVector("portuguese", x.Name + " " + x.Group).Matches(EF.Functions.PlainToTsQuery("portuguese", term)) ||
            EF.Functions.ILike(x.Name, pattern, "\\") || EF.Functions.ILike(x.Group, pattern, "\\") ||
            (normalized != "" && (x.Slug.Contains(normalized) || x.GroupSlug.Contains(normalized))));
    }
    if (!string.IsNullOrWhiteSpace(group)) query = query.Where(x => x.GroupSlug == group);
    var total = await query.CountAsync(ct);
    var items = await query.OrderBy(x => x.Group).ThenBy(x => x.Name).Skip((currentPage - 1) * 24).Take(24)
        .Select(x => new { x.Id, x.Name, x.Slug, x.Group, x.GroupSlug, x.ImageUrl }).ToListAsync(ct);
    return Results.Ok(new { items, total, page = currentPage, pageSize = 24 });
});
api.MapGet("/part-types/groups", async (StoreDbContext db, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.PartTypeGroupsKey,
        () => db.PartTypes.AsNoTracking().GroupBy(x => new { x.Group, x.GroupSlug })
            .Select(x => new PartTypeGroupOption(x.Key.Group, x.Key.GroupSlug, x.Count())).OrderBy(x => x.Name).ToListAsync(ct), ct));
api.MapGet("/part-types/{slug}", async (string slug, StoreDbContext db, CancellationToken ct) =>
    await db.PartTypes.AsNoTracking().Where(x => x.Slug == slug)
        .Select(x => new { x.Id, x.Name, x.Slug, x.Group, x.GroupSlug, x.ImageUrl }).FirstOrDefaultAsync(ct) is { } type
            ? Results.Ok(type) : Results.NotFound());
api.MapPost("/part-types/{slug}/purchase-requests", async (string slug, HttpContext context, PartTypePurchaseRequestInput input, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    if (input.Quantity is < 1 or > 99) return Results.ValidationProblem(new Dictionary<string, string[]> { ["quantity"] = ["Informe uma quantidade entre 1 e 99."] });
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    var partTypeId = await db.PartTypes.Where(x => x.Slug == slug).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    if (partTypeId is null) return Results.NotFound();
    var request = new PartTypePurchaseRequest { UserId = userId.Value, PartTypeId = partTypeId.Value, Quantity = input.Quantity };
    db.PartTypePurchaseRequests.Add(request);
    await db.SaveChangesAsync(ct);
    return Results.Accepted(value: new { request.Id, message = "Solicitação registrada. A equipe confirmará preço e disponibilidade antes de concluir a compra." });
}).RequireAuthorization().RequireRateLimiting("account");
if (webhookEnabled)
{
    api.MapPost("/payments/mercado-pago/webhooks", async (HttpContext context, StoreDbContext db, IPaymentProvider provider, PaymentNotificationQueue queue, ILogger<Program> logger, CancellationToken ct) => {
        if (context.Request.Query["type"] != "payment") return Results.Ok();
        var paymentId = context.Request.Query["data.id"].ToString();
        var requestId = context.Request.Headers["x-request-id"].ToString();
        var signature = context.Request.Headers["x-signature"].ToString();
        if (requestId.Length is < 1 or > 100 || paymentId.Length is < 1 or > 30 || !paymentId.All(char.IsDigit) ||
            !provider.VerifyWebhook(signature, requestId, paymentId)) return Results.Unauthorized();
        var now = DateTimeOffset.UtcNow;
        var notificationId = Guid.NewGuid();
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "PaymentNotifications" ("Id", "RequestId", "PaymentId", "ReceivedAt", "NextAttemptAt", "Attempts")
            VALUES ({notificationId}, {requestId}, {paymentId}, {now}, {now}, 0)
            ON CONFLICT ("RequestId") DO NOTHING
            """, ct);
        if (inserted == 1)
        {
            try { await queue.PublishAsync(notificationId, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception exception) { logger.LogWarning(exception, "Fila de pagamentos indisponível; inbox será processada pelo polling."); }
        }
        return Results.Accepted();
    });
}
api.MapGet("/vehicles/makes", async (StoreDbContext db, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.VehicleMakesKey,
        () => db.VehicleMakes.AsNoTracking().OrderBy(x => x.Name).Select(x => new VehicleMakeOption(x.Id, x.Name)).ToListAsync(ct), ct));
api.MapGet("/vehicles/models", async (Guid makeId, StoreDbContext db, CancellationToken ct) => await db.VehicleModels.AsNoTracking().Where(x => x.MakeId == makeId).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync(ct));
api.MapGet("/vehicles/versions", async (Guid modelId, StoreDbContext db, CancellationToken ct) => await db.VehicleVersions.AsNoTracking().Where(x => x.ModelId == modelId).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.StartYear, x.EndYear }).ToListAsync(ct));
api.MapGet("/categories", async (StoreDbContext db, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.CategoriesKey,
        () => db.Categories.AsNoTracking().Where(x => x.Active).OrderBy(x => x.Name).Select(x => new CategoryOption(x.Id, x.Name, x.Slug, x.ParentId)).ToListAsync(ct), ct));
api.MapGet("/brands", async (StoreDbContext db, CatalogTaxonomyCache cache, CancellationToken ct) =>
    await cache.GetOrLoadAsync(CatalogTaxonomyCache.BrandsKey,
        () => db.Brands.AsNoTracking().Where(x => x.Slug != "marca-a-confirmar").OrderBy(x => x.Name).Select(x => new BrandOption(x.Id, x.Name, x.Slug)).ToListAsync(ct), ct));
api.MapGet("/products", async Task<IResult> (StoreDbContext primary, string? q, string? category, string? brand, string? vehicleType, Guid? vehicleVersion, int? year, decimal? minPrice, decimal? maxPrice, string? sort, int? page, CancellationToken ct) => {
    if (!CatalogQueries.Valid(q, minPrice, maxPrice))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["filters"] = ["Busca ou faixa de preço inválida."] });
    if (sort is not (null or "name" or "price_asc" or "price_desc" or "newest"))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["sort"] = ["Ordenação inválida."] });
    var currentPage = Math.Clamp(page ?? 1, 1, 10000);
    { var db = primary;
        var query = CatalogQueries.Filter(db, q, category, brand, vehicleType, vehicleVersion, year, minPrice, maxPrice);
        var ordered = sort switch {
            "price_asc" => query.OrderBy(x => x.Price),
            "price_desc" => query.OrderByDescending(x => x.Price),
            "newest" => query.OrderByDescending(x => x.CreatedAt),
            _ => query.OrderBy(x => x.Name)
        };
        if (currentPage == 1)
        {
            var firstRows = await ordered.ThenBy(x => x.Id).Take(25).Select(x => new { x.Id, x.Name, x.Slug, x.Sku, Price = x.Price, Brand = x.Brand.Name, Category = x.Category.Name, ImageUrl = x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault() }).ToListAsync(ct);
            var hasMore = firstRows.Count > 24;
            var itemsPage1 = hasMore ? firstRows.Take(24).ToList() : firstRows;
            var totalPage1 = hasMore ? await query.CountAsync(ct) : itemsPage1.Count;
            return Results.Ok(new { items = itemsPage1, total = totalPage1, page = 1, pageSize = 24 });
        }
        var total = await query.CountAsync(ct);
        if ((currentPage - 1) * 24 >= total) return Results.Ok(new { items = Array.Empty<object>(), total, page = currentPage, pageSize = 24 });
        var items = await ordered.ThenBy(x => x.Id).Skip((currentPage - 1) * 24).Take(24).Select(x => new { x.Id, x.Name, x.Slug, x.Sku, Price = x.Price, Brand = x.Brand.Name, Category = x.Category.Name, ImageUrl = x.Images.OrderBy(i => i.SortOrder).Select(i => i.Url).FirstOrDefault() }).ToListAsync(ct);
        return Results.Ok(new { items, total, page = currentPage, pageSize = 24 });
    }
});
api.MapGet("/products/facets", async Task<IResult> (StoreDbContext primary, CatalogTaxonomyCache cache, string? q, string? category, string? brand, string? vehicleType, Guid? vehicleVersion, int? year, decimal? minPrice, decimal? maxPrice, CancellationToken ct) => {
    if (!CatalogQueries.Valid(q, minPrice, maxPrice))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["filters"] = ["Busca ou faixa de preço inválida."] });
    async Task<ProductFacetsResult> LoadFacets() {
        var query = CatalogQueries.Filter(primary, q, category, brand, vehicleType, vehicleVersion, year, minPrice, maxPrice);
        var categories = await query.GroupBy(x => new { x.Category.Slug, x.Category.Name })
            .OrderBy(x => x.Key.Name)
            .Select(x => new ProductFacetOption(x.Key.Slug, x.Key.Name, x.Count())).ToListAsync(ct);
        var brands = await query.GroupBy(x => new { x.Brand.Slug, x.Brand.Name })
            .OrderBy(x => x.Key.Name)
            .Select(x => new ProductFacetOption(x.Key.Slug, x.Key.Name, x.Count())).ToListAsync(ct);
        return new ProductFacetsResult(categories, brands);
    }
    var isUnfilteredPublic = string.IsNullOrWhiteSpace(q) && string.IsNullOrWhiteSpace(category) && string.IsNullOrWhiteSpace(brand)
        && string.IsNullOrWhiteSpace(vehicleType) && vehicleVersion is null && year is null && minPrice is null && maxPrice is null;
    if (!isUnfilteredPublic) return Results.Ok(await LoadFacets());
    return Results.Ok(await cache.GetOrLoadAsync("catalog:product-facets:v1:all", LoadFacets, ct, TimeSpan.FromSeconds(5)));
});
api.MapGet("/products/{slug}", async (string slug, StoreDbContext db, CancellationToken ct) => {
    var product = await CatalogQueries.Purchasable(db).Where(x => x.Slug == slug).Select(x => new { x.Id, x.Name, x.Slug, x.Sku, x.ManufacturerCode, x.ShortDescription, x.Description, Price = x.Price, Brand = x.Brand.Name, BrandSlug = x.Brand.Slug, Category = x.Category.Name, CategorySlug = x.Category.Slug, x.WeightKg, x.HeightCm, x.WidthCm, x.LengthCm, Images = x.Images.OrderBy(i => i.SortOrder).Select(i => new { i.Id, i.Url, i.AltText }).ToList() }).FirstOrDefaultAsync(ct);
    return product is null ? Results.NotFound() : Results.Ok(product);
});
api.MapGet("/products/{slug}/applications", async (string slug, StoreDbContext db, CancellationToken ct) => await db.ProductApplications.AsNoTracking().Where(x => x.Product.Slug == slug && x.Product.Published && x.Product.CompatibilitySourceReference != null).OrderBy(x => x.VehicleVersion.Model.Make.Name).ThenBy(x => x.VehicleVersion.Model.Name).Take(200).Select(x => new { Make = x.VehicleVersion.Model.Make.Name, Model = x.VehicleVersion.Model.Name, Version = x.VehicleVersion.Name, x.StartYear, x.EndYear, x.Restriction }).ToListAsync(ct));
api.MapPost("/products/{slug}/shipping-quote", async (string slug, HttpContext context, ProductShippingQuoteRequest input, StoreDbContext db, IServiceProvider services, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    if (input.Cep is not { Length: 8 } || !input.Cep.All(char.IsDigit) || input.Quantity is < 1 or > 99)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["cep"] = ["Informe um CEP com oito dígitos e quantidade entre 1 e 99."] });
    var provider = services.GetService<IShippingProvider>();
    if (provider is null) return Results.Problem("Frete não configurado.", statusCode: 503);
    var product = await CatalogQueries.Purchasable(db).Where(x => x.Slug == slug)
        .Select(x => new { x.Sku, x.Price, x.WeightKg, x.HeightCm, x.WidthCm, x.LengthCm }).FirstOrDefaultAsync(ct);
    if (product is null) return Results.NotFound();
    if (product.WeightKg is null or <= 0 || product.HeightCm is null or <= 0 || product.WidthCm is null or <= 0 || product.LengthCm is null or <= 0)
        return Results.Conflict(new { message = "Revise disponibilidade, peso e dimensões do produto." });
    var items = new[] { new ShippingProduct(product.Sku, product.WidthCm.Value, product.HeightCm.Value, product.LengthCm.Value, product.WeightKg.Value, product.Price, input.Quantity) };
    try { return Results.Ok(await provider.QuoteAsync(input.Cep, items, ct)); }
    catch (HttpRequestException) { return Results.Problem("Serviço de frete indisponível.", statusCode: 503); }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem("Tempo de cotação excedido.", statusCode: 503); }
    catch (System.Text.Json.JsonException) { return Results.Problem("Resposta de frete inválida.", statusCode: 502); }
}).RequireRateLimiting("account");
static bool SameOrigin(HttpContext context)
{
    var origin = context.Request.Headers.Origin.ToString();
    return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
        string.Equals(uri.Host, context.Request.Host.Host, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(uri.Scheme, context.Request.Scheme, StringComparison.OrdinalIgnoreCase) && uri.Port == (context.Request.Host.Port ?? (uri.Scheme == "https" ? 443 : 80));
}
static Guid? CustomerId(HttpContext context) => Guid.TryParse(context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
api.MapGet("/orders/preparation", (IWebHostEnvironment environment) =>
    Results.Ok(new { enabled = environment.IsEnvironment("Testing") })).RequireAuthorization();
api.MapGet("/orders", async (HttpContext context, StoreDbContext db, int? page, CancellationToken ct) => {
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    if (page is < 1 or > 100000) return Results.BadRequest();
    context.Response.Headers.CacheControl = "no-store";
    var orders = await db.Orders.AsNoTracking().Where(x => x.BuyerAccountId == userId)
        .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Skip(((page ?? 1) - 1) * 25).Take(25)
        .Select(x => new { x.Id, x.Status, x.CreatedAt, x.ItemsTotal }).ToListAsync(ct);
    return Results.Ok(orders);
}).RequireAuthorization();
api.MapGet("/orders/{id:guid}", async (Guid id, HttpContext context, StoreDbContext db, CancellationToken ct) => {
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    var order = await db.Orders.AsNoTracking().Where(x => x.Id == id && x.BuyerAccountId == userId)
        .Select(x => new { x.Id, x.Status, x.BuyerName, x.BuyerEmail, x.BuyerPhone,
            x.ShippingCep, x.ShippingStreet, x.ShippingNumber, x.ShippingComplement, x.ShippingNeighborhood, x.ShippingCity, x.ShippingState,
            x.ShippingServiceId, x.ShippingServiceName, x.ShippingDeliveryDays, x.ItemsTotal, x.ShippingTotal, Total = x.ItemsTotal + x.ShippingTotal, x.CreatedAt,
            Items = x.Items.Select(i => new { i.ProductId, i.Sku, i.Name, i.Quantity, i.UnitPrice }).ToList() }).FirstOrDefaultAsync(ct);
    context.Response.Headers.CacheControl = "no-store";
    return order is null ? Results.NotFound() : Results.Ok(order);
}).RequireAuthorization();
api.MapPost("/orders", async (HttpContext context, CreateCustomerOrder input, StoreDbContext db, IServiceProvider services, IWebHostEnvironment environment, CancellationToken ct) => {
    if (!environment.IsEnvironment("Testing")) return Results.NotFound();
    if (!SameOrigin(context)) return Results.StatusCode(403);
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    if (input.AccountId is not null && input.AccountId != userId) return Results.StatusCode(403);
    var provider = services.GetService<IShippingProvider>();
    if (provider is null) return Results.Problem("Frete não configurado.", statusCode: 503);
    try {
        var result = await new CustomerOrderService(db, provider).CreateAsync(userId.Value, input.Address, input.ShippingServiceId, context.Request.Headers["Idempotency-Key"].ToString(), ct, input.ReviewedItems, input.ReviewedShippingPrice);
        return result.Outcome switch {
            ReserveOrderOutcome.Created => Results.Created($"/api/v1/orders/{result.OrderId}", new { id = result.OrderId }),
            ReserveOrderOutcome.Replayed => Results.Ok(new { id = result.OrderId }),
            _ => Results.Conflict(new { message = "Carrinho, produtos ou opção de entrega inválidos, ou chave já utilizada." })
        };
    }
    catch (ArgumentException) { return Results.BadRequest(new { message = "Dados do pedido inválidos." }); }
    catch (HttpRequestException) { return Results.Problem("Serviço de frete indisponível.", statusCode: 503); }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem("Tempo de cotação excedido.", statusCode: 503); }
    catch (System.Text.Json.JsonException) { return Results.Problem("Resposta de frete inválida.", statusCode: 502); }
}).RequireAuthorization().RequireRateLimiting("account");
api.MapPost("/checkout/quote", async (HttpContext context, ShippingQuoteRequest input, StoreDbContext db, IServiceProvider services, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    if (input.Cep is not { Length: 8 } || !input.Cep.All(char.IsDigit)) return Results.ValidationProblem(new Dictionary<string,string[]> { ["cep"] = ["Informe um CEP com oito dígitos."] });
    var provider = services.GetService<IShippingProvider>();
    if (provider is null) return Results.Problem("Frete não configurado.", statusCode: 503);
    var userId = CustomerId(context);
    var cartId = await db.Carts.Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    if (cartId is null) return Results.BadRequest(new { message = "Carrinho vazio." });
    var cart = await db.Carts.AsNoTracking().Include(x => x.Items).ThenInclude(x => x.Product).FirstOrDefaultAsync(x => x.Id == cartId && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
    if (cart is null || cart.Items.Count == 0) return Results.BadRequest(new { message = "Carrinho vazio." });
    if (cart.Items.Any(x => !x.Product.Published || x.Product.Inactive || x.Product.Price <= 0 || !ProductPublicationPolicy.ValidReference(x.Product.PriceSourceReference) || x.Quantity is < 1 or > 99 || x.Product.WeightKg is null or <= 0 || x.Product.HeightCm is null or <= 0 || x.Product.WidthCm is null or <= 0 || x.Product.LengthCm is null or <= 0)) return Results.Conflict(new { message = "Revise os produtos, peso e dimensões." });
    var products = cart.Items.Select(x => new ShippingProduct(x.Product.Sku, x.Product.WidthCm!.Value, x.Product.HeightCm!.Value, x.Product.LengthCm!.Value, x.Product.WeightKg!.Value, x.Product.Price, x.Quantity)).ToArray();
    try { return Results.Ok(await provider.QuoteAsync(input.Cep, products, ct)); }
    catch (HttpRequestException) { return Results.Problem("Serviço de frete indisponível. Tente novamente.", statusCode: 503); }
    catch (TaskCanceledException) when (!ct.IsCancellationRequested) { return Results.Problem("Tempo de cotação excedido. Tente novamente.", statusCode: 503); }
    catch (System.Text.Json.JsonException) { return Results.Problem("Resposta de frete inválida.", statusCode: 502); }
}).RequireAuthorization().RequireRateLimiting("account");
api.MapGet("/cart", async (HttpContext context, StoreDbContext db, CancellationToken ct) => {
    var userId = CustomerId(context);
    var id = await db.Carts.Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    if (id is null) return Results.Ok(new { items = Array.Empty<object>(), subtotal = 0m });
    var cart = await db.Carts.AsNoTracking().Where(x => x.Id == id && x.ExpiresAt > DateTimeOffset.UtcNow)
        .Select(x => new { Items = x.Items.Select(i => new { i.Id, i.ProductId, i.Product.Name, i.Product.Slug, i.Product.Sku, i.Quantity, i.Product.Price, i.ReviewedUnitPrice, i.Product.Published, i.Product.Inactive, i.Product.CatalogVisible, i.Product.PriceSourceReference }).ToList() }).FirstOrDefaultAsync(ct);
    if (cart is null) return Results.Ok(new { items = Array.Empty<object>(), subtotal = 0m });
    var items = cart.Items.Select(i => new { i.Id, i.ProductId, i.Name, i.Slug, i.Quantity,
        price = i.Published && !i.Inactive && i.Price > 0 && ProductPublicationPolicy.ValidReference(i.PriceSourceReference) ? (decimal?)i.Price : null,
        needsReview = !i.Published || i.Inactive || i.Price <= 0 || !ProductPublicationPolicy.ValidReference(i.PriceSourceReference) || i.ReviewedUnitPrice != i.Price,
        isConsultation = !i.Inactive && i.CatalogVisible && i.Sku.StartsWith("57BR-", StringComparison.Ordinal) && (!i.Published || i.Price <= 0 || !ProductPublicationPolicy.ValidReference(i.PriceSourceReference)),
        productUnavailable = (i.Inactive || !i.Published || i.Price <= 0 || !ProductPublicationPolicy.ValidReference(i.PriceSourceReference)) && (i.Inactive || !i.CatalogVisible || !i.Sku.StartsWith("57BR-", StringComparison.Ordinal)) }).ToList();
    return Results.Ok(new { items, subtotal = items.Sum(x => (x.price ?? 0m) * x.Quantity) });
}).RequireAuthorization();
api.MapPost("/cart/items", async (HttpContext context, AddCartItem input, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    if (input.Quantity is < 1 or > 99) return Results.ValidationProblem(new Dictionary<string,string[]> { ["quantity"] = ["Informe uma quantidade entre 1 e 99."] });
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    var key = context.Request.Headers["Idempotency-Key"].ToString();
    if (key.Length is < 16 or > 100 || !key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        return Results.ValidationProblem(new Dictionary<string,string[]> { ["Idempotency-Key"] = ["Informe uma chave de operação válida."] });
    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId.Value.ToString()}, 0))", ct);
    var prior = await db.CartOperations.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId && x.Key == key, ct);
    if (prior is not null)
        return prior.ProductId == input.ProductId && prior.Quantity == input.Quantity ? Results.NoContent() : Results.Conflict(new { message = "Chave já usada para outra operação." });
    var product = await db.Products.FirstOrDefaultAsync(x => x.Id == input.ProductId && !x.Inactive && (x.Published || (x.CatalogVisible && x.Sku.StartsWith("57BR-"))), ct);
    if (product is null || !(CatalogQueries.HasVerifiedPrice(product) || CatalogQueries.IsPublicConsultation(product))) return Results.NotFound();
    var id = await db.Carts.Where(x => x.UserId == userId).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    var cart = id is null ? null : await db.Carts.FirstOrDefaultAsync(x => x.Id == id, ct);
    if (cart is null) { cart = new Cart { UserId = userId, ExpiresAt = DateTimeOffset.UtcNow.AddYears(10) }; db.Carts.Add(cart); }
    if (cart.ExpiresAt <= DateTimeOffset.UtcNow) { await db.CartItems.Where(x => x.CartId == cart.Id).ExecuteDeleteAsync(ct); cart.ExpiresAt = DateTimeOffset.UtcNow.AddYears(10); }
    var item = await db.CartItems.FirstOrDefaultAsync(x => x.CartId == cart.Id && x.ProductId == input.ProductId, ct);
    var quantity = (item?.Quantity ?? 0) + input.Quantity;
    if (quantity > 99) return Results.Conflict(new { message = "Quantidade máxima excedida." });
    if (item is null) db.CartItems.Add(new CartItem { CartId = cart.Id, ProductId = input.ProductId, Quantity = quantity, ReviewedUnitPrice = CatalogQueries.HasVerifiedPrice(product) ? product.Price : null }); else item.Quantity = quantity;
    var cutoff = DateTimeOffset.UtcNow.AddDays(-7);
    await db.CartOperations.Where(x => x.UserId == userId.Value && x.CreatedAt < cutoff).ExecuteDeleteAsync(ct);
    db.CartOperations.Add(new CartOperation { UserId = userId.Value, Key = key, ProductId = input.ProductId, Quantity = input.Quantity });
    await db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    return Results.NoContent();
}).RequireAuthorization();
api.MapDelete("/cart/items/{itemId:guid}", async (Guid itemId, HttpContext context, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId.Value.ToString()}, 0))", ct);
    var id = await db.Carts.Where(x => x.UserId == userId && x.ExpiresAt > DateTimeOffset.UtcNow).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    if (id is null) return Results.NotFound();
    var item = await db.CartItems.FirstOrDefaultAsync(x => x.Id == itemId && x.CartId == id, ct);
    if (item is null) return Results.NotFound();
    db.CartItems.Remove(item); await db.SaveChangesAsync(ct); await transaction.CommitAsync(ct); return Results.NoContent();
}).RequireAuthorization();
api.MapPatch("/cart/items/{itemId:guid}", async (Guid itemId, HttpContext context, UpdateCartItem input, StoreDbContext db, CancellationToken ct) => {
    if (!SameOrigin(context)) return Results.StatusCode(403);
    if (input.Quantity is < 1 or > 99) return Results.ValidationProblem(new Dictionary<string,string[]> { ["quantity"] = ["Informe uma quantidade entre 1 e 99."] });
    var userId = CustomerId(context);
    if (userId is null) return Results.Unauthorized();
    await using var transaction = await db.Database.BeginTransactionAsync(ct);
    await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({userId.Value.ToString()}, 0))", ct);
    var id = await db.Carts.Where(x => x.UserId == userId && x.ExpiresAt > DateTimeOffset.UtcNow).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(ct);
    if (id is null) return Results.NotFound();
    var item = await db.CartItems.FirstOrDefaultAsync(x => x.Id == itemId && x.CartId == id, ct);
    if (item is null) return Results.NotFound();
    var product = await db.Products.AsNoTracking().FirstAsync(x => x.Id == item.ProductId, ct);
    if (!(CatalogQueries.HasVerifiedPrice(product) || CatalogQueries.IsPublicConsultation(product))) return Results.Conflict(new { message = "Produto indisponível. Remova-o do carrinho." });
    if (!CatalogQueries.HasVerifiedPrice(product) && input.ReviewedUnitPrice is not null) return Results.Conflict(new { message = "Preço ainda não disponível." });
    if (input.ReviewedUnitPrice is not null && input.ReviewedUnitPrice != product.Price) return Results.Conflict(new { message = "O preço mudou novamente. Revise o valor atual." });
    item.Quantity = input.Quantity;
    if (input.ReviewedUnitPrice == product.Price) item.ReviewedUnitPrice = product.Price;
    await db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    return Results.NoContent();
}).RequireAuthorization();static async Task BootstrapAdmin(IServiceProvider services, IConfiguration configuration)
{
    var email = configuration["BootstrapAdmin:Email"]; var password = configuration["BootstrapAdmin:Password"];
    if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(password)) return;
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) throw new InvalidOperationException("Informe e-mail e senha apenas no bootstrap inicial; remova ambas as variáveis depois.");
    var owner = services.GetRequiredService<AdminOwner>();
    if (!owner.Matches(email)) throw new InvalidOperationException("E-mail administrativo não autorizado.");
    email = owner.Email;
    var users = services.GetRequiredService<UserManager<StoreUser>>(); var roles = services.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
    if (!await roles.RoleExistsAsync("Administrator")) { var roleResult = await roles.CreateAsync(new IdentityRole<Guid>("Administrator")); if (!roleResult.Succeeded) throw new InvalidOperationException("Falha ao criar papel administrativo."); }
    var existingAdmins = await users.GetUsersInRoleAsync("Administrator");
    if (existingAdmins.Count > 1 || (existingAdmins.Count == 1 && !string.Equals(existingAdmins[0].Email, email, StringComparison.OrdinalIgnoreCase)))
        throw new InvalidOperationException("Já existe outra conta administrativa. Remova as credenciais de bootstrap e investigue a divergência.");
    // Never elevate an account that could have been registered through the public endpoint.
    var existing = await users.FindByEmailAsync(email);
    if (existing is not null)
    {
        if (await users.IsInRoleAsync(existing, "Administrator")) throw new InvalidOperationException("Administrador já criado. Remova BOOTSTRAP_ADMIN_PASSWORD do ambiente antes de executar nova migração.");
        throw new InvalidOperationException("O e-mail de bootstrap já pertence a uma conta existente. Escolha outro e-mail e investigue a conta antes de prosseguir.");
    }
    var user = new StoreUser { UserName = email, Email = email, EmailConfirmed = true };
    var result = await users.CreateAsync(user, password);
    if (!result.Succeeded) throw new InvalidOperationException("Credenciais administrativas iniciais inválidas.");
    var assignment = await users.AddToRoleAsync(user, "Administrator");
    if (!assignment.Succeeded) throw new InvalidOperationException("Falha ao atribuir papel administrativo.");
}
app.Run();
public sealed record AddCartItem(Guid ProductId, int Quantity);
public sealed record UpdateCartItem(int Quantity, decimal? ReviewedUnitPrice);
public sealed record ShippingQuoteRequest(string Cep);
public sealed record CreateCustomerOrder(OrderDeliveryAddress Address, string ShippingServiceId, IReadOnlyList<OrderReviewItem>? ReviewedItems, decimal? ReviewedShippingPrice, Guid? AccountId);
public sealed record ProductShippingQuoteRequest(string Cep, int Quantity);
public partial class Program;
