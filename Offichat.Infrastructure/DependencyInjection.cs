using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Offichat.Application.Accounts;
using Offichat.Application.Office;
using Offichat.Infrastructure.Accounts;
using Offichat.Infrastructure.Chat;
using Offichat.Infrastructure.Persistence;

namespace Offichat.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString) =>
        services
            .AddDbContext<OffichatDbContext>(options => options.UseNpgsql(connectionString))
            .AddScoped<IAccountService, AccountService>()
            .AddScoped<IChatHistory, ChatHistory>();
}
