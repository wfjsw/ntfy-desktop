using Microsoft.Extensions.DependencyInjection;

namespace NtfyDesktop.Features.Accounts;

public static class AccountsFeature
{
    extension(IServiceCollection services)
    {
        public void AddAccounts()
        {
            services.AddSingleton<INtfyAccountApi, NtfyAccountApi>();
            services.AddSingleton<SubscriptionSyncQueue>();
            services.AddSingleton<AccountSyncService>();
            services.AddHostedService<AccountStartupService>();
        }
    }
}
