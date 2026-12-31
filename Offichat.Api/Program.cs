using Microsoft.AspNetCore.StaticFiles;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Offichat.Api.Endpoints;
using Offichat.Api.Realtime;
using Offichat.Application.Office;
using Offichat.Application.Protocol;
using Offichat.Infrastructure;
using Offichat.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Set ConnectionStrings__DefaultConnection. See the README.");

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddOptions<OfficeOptions>().BindConfiguration(OfficeOptions.Section);
builder.Services.AddSingleton(sp => sp.GetRequiredService<IOptions<OfficeOptions>>().Value);
builder.Services.AddSingleton(sp => OfficeMap.Load(
    Path.Combine(AppContext.BaseDirectory, sp.GetRequiredService<OfficeOptions>().MapPath)));
var voice = builder.Configuration.GetSection(VoiceOptions.Section).Get<VoiceOptions>() ?? new VoiceOptions();
if (voice.IsOn())
    builder.Services.AddSingleton<IVoicePasses>(sp => new LiveKitPasses(voice, sp.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<OfficeWorld>();
builder.Services.AddSingleton<TrafficCounter>();
builder.Services.AddSingleton<ClientHandler>();
builder.Services.AddHostedService<OfficeTicker>();

builder.Services.ConfigureHttpJsonOptions(options =>
{
    foreach (var converter in ProtocolJson.Options.Converters)
        options.SerializerOptions.Converters.Add(converter);
});
builder.Services.AddProblemDetails();
builder.Services.AddAuthRateLimiter(builder.Configuration);
builder.Services.AddHealthChecks().AddDbContextCheck<OffichatDbContext>();


// The browser build is over 40 MB, most of it one file that compresses well. Only the files of the page
// are listed: compressing answers that hold a sign-in token could help someone guess it.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.MimeTypes = ["application/wasm", "text/javascript", "text/html"];
});

var allowedOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
    policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<OffichatDbContext>().Database.MigrateAsync();
}

// Load the map now, so that a broken map stops the server instead of the first person to join.
_ = app.Services.GetRequiredService<OfficeWorld>();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseCors();

// The browser build of the client is served from wwwroot when it is there.
if (Directory.Exists(app.Environment.WebRootPath))
{
    var contentTypes = new FileExtensionContentTypeProvider();
    contentTypes.Mappings[".pck"] = "application/octet-stream";
    app.UseResponseCompression();
    app.UseDefaultFiles();
    app.UseStaticFiles(new StaticFileOptions
    {
        ContentTypeProvider = contentTypes,
        // Browsers keep the files but ask whether they changed, so an update reaches everyone at once.
        OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache",
    });
}

app.UseRateLimiter();
app.UseWebSockets(new WebSocketOptions
{
    // Finds connections that vanished without closing, so nobody is left behind as a ghost.
    KeepAliveInterval = TimeSpan.FromSeconds(15),
    KeepAliveTimeout = TimeSpan.FromSeconds(15),
});

app.MapHealthChecks("/health");
app.MapAuthEndpoints();
app.Map("/ws", (HttpContext context, ClientHandler handler) => handler.HandleAsync(context));

await app.RunAsync();

/// <summary>Public so that the tests can host the server.</summary>
public partial class Program;
