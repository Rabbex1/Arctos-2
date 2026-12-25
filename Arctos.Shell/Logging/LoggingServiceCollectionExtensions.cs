using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Arctos.Shell.Logging
{
    public static class LoggingServiceCollectionExtensions
    {
        public static IServiceCollection AddArctosShellLogging(this IServiceCollection services)
        {
            services.AddLogging();
            services.TryAddSingleton<ILogStore, LogStore>();
            services.TryAddSingleton<ILogViewService, LogViewService>();
            services.TryAddSingleton<ILogSessionRegistry, LogSessionRegistry>();
            services.TryAddSingleton<LogToolWindowVM>();
            services.TryAddEnumerable(ServiceDescriptor.Singleton<ILoggerProvider, ArctosLoggerProvider>());
            return services;
        }
    }
}
