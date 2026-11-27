using CatalogoAnimes.Web;
using CatalogoAnimes.Web.Components;
using CatalogoAnimes.Web.Components.Layout;
using CatalogoAnimes.Web.Data;
using CatalogoAnimes.Web.Inventory;
using CatalogoAnimes.Web.Metadata;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using MudBlazor;
using MudBlazor.Services;

if (args is ["backup", var sourcePath, var backupPath])
{
    SqliteBackup.Create(sourcePath, backupPath);
    Console.WriteLine($"Cópia verificada: {Path.GetFullPath(backupPath)}");
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddRazorComponents().AddInteractiveServerComponents();
builder.Services.AddHttpContextAccessor();
builder.Services.AddMudServices();
builder.Services.AddTransient<MudLocalizer, CatalogLocalizer>();
builder.Services.AddLocalizationInterceptor(services => new DefaultLocalizationInterceptor(
    services.GetRequiredService<ILoggerFactory>(), services.GetRequiredService<MudLocalizer>())
{
    IgnoreDefaultEnglish = true
});
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/entrar";
    options.Cookie.Name = "CatalogoAnimes";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});
builder.Services.AddAuthorization();

var databasePath = Path.GetFullPath(
    builder.Configuration["Catalog:Database"] ?? "App_Data/catalogo.db", builder.Environment.ContentRootPath);
Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
var keys = builder.Services.AddDataProtection().SetApplicationName("CatalogoAnimes")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(Path.GetDirectoryName(databasePath)!, "chaves")));
if (OperatingSystem.IsWindows())
    keys.ProtectKeysWithDpapi();
var connectionString = new SqliteConnectionStringBuilder
{
    DataSource = databasePath,
    ForeignKeys = true,
    DefaultTimeout = 15
}.ToString();
builder.Services.AddDbContextFactory<CatalogDbContext>(options => options.UseSqlite(connectionString));
builder.Services.AddSingleton<ManualPosterStore>();
builder.Services.Configure<InventoryOptions>(builder.Configuration.GetSection("Inventory"));
builder.Services.AddSingleton<SourceService>();
builder.Services.AddSingleton<ScanQueue>();
builder.Services.AddSingleton<InventoryScanner>();
builder.Services.AddHostedService<ScanWorker>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.Configure<MetadataOptions>(builder.Configuration.GetSection("Metadata"));
builder.Services.AddHttpClient<KitsuClient>(client =>
{
    client.BaseAddress = new Uri("https://kitsu.app/api/edge/");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.api+json");
    client.Timeout = TimeSpan.FromSeconds(20);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<MyMemoryClient>(client =>
{
    client.BaseAddress = new Uri("https://api.mymemory.translated.net/");
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<MetadataProcessor>();
builder.Services.AddHostedService<MetadataWorker>();
builder.Services.AddSingleton<SynopsisTranslationWorker>();
builder.Services.AddHostedService(services => services.GetRequiredService<SynopsisTranslationWorker>());

var app = builder.Build();
var factory = app.Services.GetRequiredService<IDbContextFactory<CatalogDbContext>>();
await using (var db = await factory.CreateDbContextAsync())
{
    await db.Database.MigrateAsync();
    await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
    if (app.Environment.IsDevelopment() && app.Configuration.GetValue<bool>("Catalog:SeedDemo"))
        await DemoCatalog.SeedAsync(db, Path.Combine(Path.GetDirectoryName(databasePath)!, "Amostra"));
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/erro", createScopeForErrors: true);
    app.UseHsts();
}
app.UseAuthentication();
app.UseCatalogAccess();
app.UseAuthorization();
app.UseAntiforgery();
app.MapCatalogLogin();
app.MapFolderOpening();
app.MapGet("/anime/{animeId:int}/foto/{version:guid}", async (int animeId, Guid version, ManualPosterStore posters, HttpContext context) =>
{
    var contents = await posters.ReadAsync(animeId, version, context.RequestAborted);
    if (contents is null)
        return Results.NotFound();

    context.Response.Headers.CacheControl = "private, no-cache";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    return Results.File(contents, "image/webp", entityTag: new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{version:D}\""));
});
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveServerRenderMode();
app.Run();
