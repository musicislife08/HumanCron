using Microsoft.Extensions.DependencyInjection;

namespace HumanCron.Hangfire;

/// <summary>
/// Dependency injection registration for HumanCron.Hangfire extension
/// </summary>
/// <remarks>
/// DO NOT call AddServices() directly - it is automatically invoked by HumanCron.AddHumanCron()
/// assembly scanning when this package is installed.
/// </remarks>
public static class ServiceCollectionExtensions
{
    /// <param name="services">The service collection</param>
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Internal registration method invoked by HumanCron.AddHumanCron() assembly scanning
        /// Registers Hangfire converter services
        /// </summary>
        /// <returns>The service collection for chaining</returns>
        internal IServiceCollection AddServices()
        {
            // Using Transient lifetime - creates new instance per injection
            services.AddTransient<IHangfireCronConverter>(_ => HangfireCronConverter.Create());

            return services;
        }
    }
}
