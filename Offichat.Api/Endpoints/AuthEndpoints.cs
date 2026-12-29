using System.Threading.RateLimiting;
using Offichat.Application.Accounts;

namespace Offichat.Api.Endpoints;

public sealed record RegisterRequest(string? Username, string? Password, string? DisplayName);

public sealed record LoginRequest(string? Username, string? Password);

public static class AuthEndpoints
{
    private const string RateLimitPolicy = "auth";
    private const string BearerPrefix = "Bearer ";

    /// <summary>Limits sign-in attempts per address, which also limits password guessing.</summary>
    public static IServiceCollection AddAuthRateLimiter(this IServiceCollection services, IConfiguration config)
    {
        var perMinute = config.GetValue("RateLimits:AuthPerMinute", 20);
        return services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, _) =>
                await Problem(StatusCodes.Status429TooManyRequests, "rate_limited")
                    .ExecuteAsync(context.HttpContext);
            options.AddPolicy(RateLimitPolicy, context => RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = perMinute,
                    Window = TimeSpan.FromMinutes(1),
                }));
        });
    }

    public static void MapAuthEndpoints(this IEndpointRouteBuilder routes)
    {
        var auth = routes.MapGroup("/api/auth").RequireRateLimiting(RateLimitPolicy);

        auth.MapPost("/register", async (RegisterRequest body, IAccountService accounts, CancellationToken ct) =>
            ToResponse(
                await accounts.RegisterAsync(body.Username, body.Password, body.DisplayName, ct),
                StatusCodes.Status201Created));

        auth.MapPost("/login", async (LoginRequest body, IAccountService accounts, CancellationToken ct) =>
            ToResponse(await accounts.LoginAsync(body.Username, body.Password, ct), StatusCodes.Status200OK));

        auth.MapPost("/logout", async (HttpRequest request, IAccountService accounts, CancellationToken ct) =>
        {
            var header = request.Headers.Authorization.ToString();
            if (header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
                await accounts.LogoutAsync(header[BearerPrefix.Length..].Trim(), ct);
            return Results.NoContent();
        });
    }

    private static IResult ToResponse(AccountResult result, int successStatus) => result.Error switch
    {
        null => Results.Json(result.Value, statusCode: successStatus),
        AccountError.InvalidUsername => Problem(StatusCodes.Status400BadRequest, "invalid_username"),
        AccountError.InvalidPassword => Problem(StatusCodes.Status400BadRequest, "invalid_password"),
        AccountError.InvalidDisplayName => Problem(StatusCodes.Status400BadRequest, "invalid_display_name"),
        AccountError.UsernameTaken => Problem(StatusCodes.Status409Conflict, "username_taken"),
        AccountError.WrongCredentials => Problem(StatusCodes.Status401Unauthorized, "wrong_credentials"),
        _ => throw new InvalidOperationException($"No response for {result.Error}."),
    };

    /// <summary>Clients translate the code; they don't show the rest of the response.</summary>
    private static IResult Problem(int status, string code) =>
        Results.Problem(statusCode: status, extensions: new Dictionary<string, object?> { ["code"] = code });
}
