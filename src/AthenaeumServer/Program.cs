using System.IO.Compression;
using System.Text.Json.Serialization;
using AthenaeumServer.Api;
using AthenaeumServer.Auth;
using AthenaeumServer.Background;
using AthenaeumServer.Data;
using AthenaeumServer.Media;
using AthenaeumServer.Metadata;
using AthenaeumServer.Plugins;
using AthenaeumServer.Scanning;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Serilog;
using AthenaeumServer;
using AthenaeumServer.Hosting;

// Installer commands (setup, uninstall, config, open): no server.
if (SetupCli.Handles(args))
{
    Environment.ExitCode = SetupCli.Run(args);
    return;
}
// Restart outside a service: the new process waits for the old one to let go of the port.
RestartHelper.WaitForParent(args);
ServerConfig.Init(args);

// Any failure before or during startup is written next to the exe and to the Windows event log:
// a service that dies at start otherwise leaves nothing to read.
try
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions
    {
        Args = args,
        // As a Windows service the working directory is System32: anchor everything to the exe folder.
        ContentRootPath = AppContext.BaseDirectory,
    });
    builder.Host.UseWindowsService(o => o.ServiceName = SystemAdmin.ServiceName);
    builder.Host.UseSystemd();
    // Books are read from disks that can take their time: a few slow reads must not leave everybody else without a thread.
    ThreadPool.GetMinThreads(out var workers, out var ports);
    ThreadPool.SetMinThreads(Math.Max(workers, 48), Math.Max(ports, 48));
    // Port, Base URL and folders: the machine file written by the installers and the admin page.
    ServerConfig.AddTo(builder.Configuration);
    if (!ServerConfig.HasExplicitUrls(builder.Configuration)) builder.WebHost.UseUrls(ServerConfig.DefaultUrls);
    // What it is made of is nobody's business.
    builder.WebHost.ConfigureKestrel(k => k.AddServerHeader = false);

    var options = builder.Configuration.GetSection("Athenaeum").Get<AppOptions>() ?? new AppOptions();
    if (string.IsNullOrWhiteSpace(options.DataDir)) options.DataDir = ServerConfig.DefaultDataDir();
    if (!Path.IsPathRooted(options.DataDir)) options.DataDir = Path.Combine(AppContext.BaseDirectory, options.DataDir);
    if (options.MetadataDir.Length > 0 && !Path.IsPathRooted(options.MetadataDir)) options.MetadataDir = Path.Combine(AppContext.BaseDirectory, options.MetadataDir);
    if (options.CacheDir.Length > 0 && !Path.IsPathRooted(options.CacheDir)) options.CacheDir = Path.Combine(AppContext.BaseDirectory, options.CacheDir);
    // Folders changed in the admin page are moved now, before anything opens them.
    Relocator.Run();
    foreach (var d in new[] { options.DataDir, options.ThumbDir, options.PageCacheDir, options.UploadDir, options.LogDir }) Directory.CreateDirectory(d);
    // No secret configured: make one once and keep it with the data (nothing to set up for a plain install).
    if (string.IsNullOrWhiteSpace(options.TokenSecret))
    {
        var secretFile = Path.Combine(options.DataDir, "token-secret.txt");
        if (!File.Exists(secretFile))
        {
            File.WriteAllText(secretFile, Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(secretFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        options.TokenSecret = File.ReadAllText(secretFile).Trim();
    }
    if (options.TokenSecret.Length < 32)
        throw new InvalidOperationException("Athenaeum:TokenSecret must be at least 32 characters, or empty to let the server generate one.");

    builder.Host.UseSerilog((ctx, cfg) => cfg
        .MinimumLevel.Information()
        .MinimumLevel.Override("Microsoft", Serilog.Events.LogEventLevel.Warning)
        .MinimumLevel.Override("Microsoft.Hosting.Lifetime", Serilog.Events.LogEventLevel.Information)
        .MinimumLevel.Override("Microsoft.AspNetCore.DataProtection", Serilog.Events.LogEventLevel.Error)
        .MinimumLevel.Override("System.Net.Http.HttpClient", Serilog.Events.LogEventLevel.Warning)
        .Enrich.With<OneLineEnricher>()
        .WriteTo.Console()
        .WriteTo.File(Path.Combine(options.LogDir, "athenaeum-.log"), rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

    var s = builder.Services;
    s.AddSingleton(options);
    s.AddDbContextFactory<AppDb>(o => o.UseSqlite(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder { DataSource = options.DbPath, Cache = Microsoft.Data.Sqlite.SqliteCacheMode.Shared, Pooling = true }.ToString(), x => x.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
    s.AddScoped(sp => sp.GetRequiredService<IDbContextFactory<AppDb>>().CreateDbContext());
    s.AddMemoryCache();
    s.AddHttpClient();
    s.AddSingleton<PortalLogin>();
    s.AddHttpContextAccessor();
    s.AddSingleton<SecurityLog>();
    s.AddSingleton<AccountCheck>();
    s.AddSingleton<AthenaeumServer.OtherApps.KoreaderIndex>();
    s.AddScoped<AthenaeumServer.OtherApps.Shelf>();
    s.AddSingleton<QuickSignIn>();
    s.AddSingleton<UpdateCheck>();
    s.AddSingleton<SettingsService>();
    s.AddSingleton<TokenService>();
    s.AddSingleton<UserService>();
    s.AddSingleton<ThemeFiles>();
    s.AddSingleton<ApiKeyService>(); s.AddSingleton<DeviceBook>(); s.AddSingleton<AthenaeumServer.Care.Quay>(); s.AddSingleton<AthenaeumServer.Care.FileTools>(); s.AddSingleton<Doors>(); s.AddSingleton<Mailer>(); s.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, MayHandler>();
    s.AddSingleton<ImageService>();
    s.AddSingleton<Owls>();
    s.AddSingleton<ArchiveService>();
    s.AddSingleton<PdfKeys>(); s.AddSingleton<PdfService>();
    s.AddSingleton<PageService>();
    s.AddHostedService(sp => sp.GetRequiredService<PageService>());
    s.AddSingleton<AudioProbe>();
    s.AddSingleton<ScanStatus>();
    s.AddSingleton<ScanQueue>();
    s.AddSingleton<LibraryScanner>();
    s.AddSingleton<CustomProviderRegistry>();
    s.AddSingleton<MetadataService>();
    s.AddHostedService(sp => sp.GetRequiredService<MetadataService>());
    s.AddHostedService<OriginService>();
    s.AddHostedService<AthenaeumServer.Scanning.FamilyKeeper>();
    s.AddSingleton<ResponseCache>();
    s.AddSingleton<CatalogService>();
    s.AddSingleton<Corrections>();
    s.AddHostedService(sp => sp.GetRequiredService<CatalogService>());
    s.AddSingleton<RatingService>();
    s.AddHostedService(sp => sp.GetRequiredService<RatingService>());
    s.AddSingleton<BannerService>();
    s.AddHostedService(sp => sp.GetRequiredService<BannerService>());
    s.AddHostedService<ScanWorker>();
    s.AddSingleton<BesideService>();
    s.AddHostedService(sp => sp.GetRequiredService<BesideService>());
    s.AddSingleton<AthenaeumServer.Podcasts.FeedReader>();
    s.AddSingleton<AthenaeumServer.Podcasts.PodcastService>();
    s.AddHostedService(sp => sp.GetRequiredService<AthenaeumServer.Podcasts.PodcastService>());

    // Plugins: built-in metadata providers first, then DLLs from data/plugins.
    var plugins = new PluginManager(options.PluginsDir);
    plugins.AddBuiltIn(new BuiltInMetadataPlugin());
    using (var lf = LoggerFactory.Create(l => l.AddConsole())) plugins.LoadExternal(lf.CreateLogger("Plugins"));
    s.AddSingleton(plugins);
    s.AddSingleton<PluginSettingsStore>();
    s.AddSingleton<PluginWords>();
    s.AddSingleton<Athenaeum.Plugins.IPluginSettings>(sp => sp.GetRequiredService<PluginSettingsStore>());
    s.AddSingleton<Athenaeum.Plugins.IPluginStorage>(new PluginStorage(Path.Combine(options.DataDir, "plugin-data")));
    s.AddSingleton<Athenaeum.Plugins.ILibraryHost, LibraryHost>();
    s.AddSingleton<Athenaeum.Plugins.IShelfHost, ShelfHost>();
    s.AddSingleton<Athenaeum.Plugins.IFolderHost, FolderHost>();
    s.AddSingleton<GroupHost>();
    s.AddSingleton<Athenaeum.Plugins.IGroupHost>(x => x.GetRequiredService<GroupHost>());
    s.AddSingleton<ReadingHost>();
    s.AddSingleton<AthenaeumServer.Journals.Journal>(); s.AddSingleton<JournalHost>(); s.AddSingleton<Athenaeum.Plugins.IDeviceHost, DeviceHost>(); s.AddSingleton<Athenaeum.Plugins.IMailHost, MailHost>(); s.AddSingleton<NoticeHost>(); s.AddSingleton<Athenaeum.Plugins.INoticeHost>(x => x.GetRequiredService<NoticeHost>()); s.AddSingleton<Athenaeum.Plugins.IOutsideHost, OutsideHost>(); s.AddSingleton<TextHost>(); s.AddSingleton<Athenaeum.Plugins.ITextHost>(x => x.GetRequiredService<TextHost>()); s.AddSingleton<Athenaeum.Plugins.IJournalHost>(x => x.GetRequiredService<JournalHost>());
    s.AddSingleton<Traffic>(); s.AddHostedService(sp => sp.GetRequiredService<Traffic>()); s.AddSingleton<Vitals>(); s.AddHostedService(sp => sp.GetRequiredService<Vitals>());
    s.AddSingleton<Athenaeum.Plugins.IReadingHost>(sp => sp.GetRequiredService<ReadingHost>());
    plugins.ConfigureServices(s);

    s.AddAuthentication(TokenAuthHandler.SchemeName).AddScheme<AuthenticationSchemeOptions, TokenAuthHandler>(TokenAuthHandler.SchemeName, null);
    s.AddAuthorizationBuilder().AddPolicy("admin", p => p.RequireAuthenticatedUser().AddRequirements(new MayRequirement()));
    s.ConfigureHttpJsonOptions(o =>
    {
        o.SerializerOptions.Converters.Add(new UtcDates());
        o.SerializerOptions.Converters.Add(new JsonStringEnumConverter(System.Text.Json.JsonNamingPolicy.CamelCase));
        o.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    });
    s.AddResponseCompression(o =>
    {
        o.EnableForHttps = true;
        o.Providers.Add<BrotliCompressionProvider>();
        o.Providers.Add<GzipCompressionProvider>();
        o.MimeTypes = ["application/json", "text/plain", "text/html", "application/javascript", "text/javascript", "text/css", "image/svg+xml", "application/manifest+json", "application/xhtml+xml", "application/xml", "application/x-dtbncx+xml", "application/oebps-package+xml"];
    });
    s.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Optimal);
    s.Configure<ForwardedHeadersOptions>(o => Guards.Trust(o, options.TrustedProxies));

    OtherBooks.Folder = Path.Combine(options.CacheRoot, "books");
    var app = builder.Build();

    // Database: create or migrate, then tune SQLite for many readers and one writer.
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDb>();
        // Whoever comes while an older database is updated finds a page that says so.
        var page = DatabaseUpdate.Needed(db, options.DbPath) ? UpdatePage.StartAsync(args, options).GetAwaiter().GetResult() : null;
        try
        {
            DatabaseUpdate.RunAsync(db, options.DbPath, SystemEndpoints.Version, Upgrades.RunAsync, x => app.Logger.LogInformation("{Message}", x), x => { if (page != null) page.Step = x; }).GetAwaiter().GetResult();
        }
        finally { page?.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
        // Names, password hashes and the keys of the sources: not for the other accounts of the machine. (On Windows the installer closes the folder.)
        if (!OperatingSystem.IsWindows())
            foreach (var f in new[] { options.DbPath, options.DbPath + "-wal", options.DbPath + "-shm" }.Where(File.Exists))
                try { File.SetUnixFileMode(f, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA temp_store=MEMORY; PRAGMA mmap_size=268435456;");
        if (!db.Libraries.Any() && options.SeedLibraries.Count > 0)
        {
            var order = 0;
            foreach (var seed in options.SeedLibraries)
                db.Libraries.Add(new Library { Name = seed.Name, Kind = seed.Kind, Paths = string.Join('\n', seed.Paths), Adult = seed.Adult, FetchMetadata = seed.FetchMetadata ?? !seed.Adult, Grouping = seed.Grouping, SortOrder = order++ });
            db.SaveChanges();
        }
    }

    Desk.Load(app.Services.GetRequiredService<SettingsService>().Get("tasks.paused"));
    AthenaeumServer.Care.NameRules.Load(app.Services.GetRequiredService<SettingsService>().Get("names.rules"));
    // Before the first question to a source: what they answered last time is there.
    app.Services.GetRequiredService<ResponseCache>();

    app.UseForwardedHeaders();
    app.UseRealVisitor();
    app.UseGuards();
    app.UseOwnPagesOnly();
    // Base URL: everything also answers under /srv (the IIS proxy keeps the prefix).
    if (!string.IsNullOrWhiteSpace(options.BaseUrl) && options.BaseUrl != "/") app.UsePathBase("/" + options.BaseUrl.Trim('/'));
    app.UseRouting();
    app.UseResponseCompression();
    WebUi.UseWebUi(app);
    app.UseSerilogRequestLogging(o =>
    {
        o.GetLevel = (ctx, elapsed, ex) => ex != null || ctx.Response.StatusCode >= 500 ? Serilog.Events.LogEventLevel.Error
            : elapsed > 1000 ? Serilog.Events.LogEventLevel.Warning : Serilog.Events.LogEventLevel.Debug;
    });
    app.Use((ctx, next) => ctx.RequestServices.GetRequiredService<Traffic>().Follow(ctx, next));
    app.UseAuthentication();
    app.Use(KeyScope.Follow);
    app.UseAuthorization();
    app.UseMiddleware<SightGuard>();
    app.Use(ChangeLog.Follow);
    // Who writes: a request of an administrator about one book, or anything else. The database keeps the two apart.
    app.Use(async (ctx, next) => { AthenaeumServer.Data.ByHand.Now = AthenaeumServer.Data.ByHand.Of(ctx.Request.Method, ctx.Request.Path); await next(); });

    app.MapSystem();
    app.MapSystemAdmin();
    app.MapLocalAccounts();
    app.MapSecurity();
    app.MapQuickSignIn();
    app.MapAccounts(); app.MapDevices(); app.MapDoors(); app.MapChanges();
    app.MapBrowse(); app.MapFind(); app.MapLists(); app.MapShelves(); app.MapPeek();
    app.MapMedia(); app.MapBookText(); app.MapChapters(); app.MapCast(); AthenaeumServer.Journals.JournalEndpoints.MapJournal(app); AthenaeumServer.Journals.MarkEndpoints.MapMarks(app); Fonts.MapFonts(app, options.DataDir);
    app.MapLinks();
    app.MapWays();
    app.MapAdmin(); app.MapObservatory(); app.MapTasks(); HouseEndpoints.Map(app); PaperEndpoints.Map(app); AthenaeumServer.Care.CareEndpoints.MapCare(app); AthenaeumServer.Care.QuayEndpoints.MapQuay(app); AthenaeumServer.Care.FileToolEndpoints.MapFileTools(app); app.MapSagas(); app.MapArrange();
    app.MapMetadata();
    app.MapCatalog();
    app.MapThemes();
    app.MapDeletion();
    app.MapPeople();
    app.MapBookPictures();
    AthenaeumServer.Podcasts.PodcastEndpoints.MapPodcasts(app);
    AthenaeumServer.OtherApps.Opds.MapOpds(app);
    AthenaeumServer.OtherApps.Komga.MapKomga(app);
    AthenaeumServer.OtherApps.Koreader.MapKoreader(app);
    AthenaeumServer.OtherApps.KoreaderPlus.MapKoreaderPlus(app);
    plugins.MapEndpoints(app, app.Logger);
    WebUi.MapWebUiFallback(app);
    // For the tests: every door there is, and who may go through it.
    if (Environment.GetEnvironmentVariable("ATHENAEUM_ROUTES") is { Length: > 0 } list) app.Lifetime.ApplicationStarted.Register(() => File.WriteAllLines(list, app.Services.GetRequiredService<Microsoft.AspNetCore.Routing.EndpointDataSource>().Endpoints.OfType<Microsoft.AspNetCore.Routing.RouteEndpoint>().Select(e =>
        $"{string.Join(',', e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? ["*"])}\t/{e.RoutePattern.RawText?.TrimStart('/')}\t{(e.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() != null ? "open" : string.Join('+', e.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>().Select(a => a.Policy ?? "signed").Concat(e.Metadata.GetOrderedMetadata<Microsoft.AspNetCore.Authorization.AuthorizationPolicy>().Select(p => p.Requirements.OfType<Microsoft.AspNetCore.Authorization.Infrastructure.RolesAuthorizationRequirement>().Any() ? "admin" : "signed"))))}")));

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    StartupFailure.Report(ex);
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
