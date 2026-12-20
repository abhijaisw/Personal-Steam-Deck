using System.Net;
using System.Runtime.Versioning;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using PersonalDeck.Application;
using PersonalDeck.Contracts.Serialization;
using PersonalDeck.Core.Interfaces;
using PersonalDeck.Desktop.Configuration;
using PersonalDeck.Desktop.Discovery;
using PersonalDeck.Desktop.Executors;
using PersonalDeck.Desktop.Hubs;
using PersonalDeck.Desktop.Pipeline;
using PersonalDeck.Desktop.Security;
using PersonalDeck.Infrastructure;
using PersonalDeck.Infrastructure.Persistence;
using PersonalDeck.Web;
using PersonalDeck.Web.Services;

namespace PersonalDeck.Desktop.Host;

[SupportedOSPlatform("windows10.0.19041.0")]
public static class DesktopServerBuilder
{
    public static void ConfigureBuilder(WebApplicationBuilder builder)
    {
        builder.Services
            .AddOptions<DesktopAgentOptions>()
            .Bind(builder.Configuration.GetSection(DesktopAgentOptions.SectionName))
            .ValidateDataAnnotations()
            .ValidateOnStart();

        builder.Services.AddSingleton(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<DesktopAgentOptions>>().Value;
            return HostIdentityAndCertProvider.LoadOrCreate(opts.DataDirectory, opts.HostId, opts.HostName);
        });

        builder.Services.AddPersonalDeckApplication();
        builder.Services.AddPersonalDeckInfrastructure("Data Source=:memory:");
        builder.Services.RemoveAll<SqliteConnectionFactory>();
        builder.Services.AddSingleton(sp =>
        {
            var opts = sp.GetRequiredService<IOptions<DesktopAgentOptions>>().Value;
            Directory.CreateDirectory(opts.DataDirectory);
            var dbPath = Path.Combine(opts.DataDirectory, "personaldeck.db");
            var factory = new SqliteConnectionFactory($"Data Source={dbPath};Pooling=True");
            SqliteSchemaInitializer.EnsureInitialized(factory);
            return factory;
        });

        builder.Services.AddSingleton<HubConnectionRegistry>();
        builder.Services.AddSingleton<ActionExecutionChannel>();
        builder.Services.AddSingleton<PersonalDeck.Desktop.Companion.RemoteControlGate>();
        builder.Services.AddSingleton<PersonalDeck.Desktop.Companion.IPcController, PersonalDeck.Desktop.Companion.WindowsPcController>();
        builder.Services.AddHostedService<ProfileSeedingHostedService>();
        builder.Services.AddHostedService<ActionExecutionWorker>();
        builder.Services.AddHostedService<LanDiscoveryBeaconService>();
        if (!builder.Environment.IsEnvironment("Testing"))
        {
            builder.Services.AddHostedService<PersonalDeck.Desktop.Connectivity.BluetoothRfcommHostService>();
        }

        builder.Services.AddSingleton<IActionExecutor, Win32SendInputExecutor>();
        builder.Services.AddSingleton<IActionExecutor, SystemControlExecutor>();
        builder.Services.AddSingleton<IActionExecutor, AppLaunchExecutor>();
        builder.Services.AddSingleton<IActionExecutor, AllowlistedScriptExecutor>();
        builder.Services.AddSingleton<IActionExecutor, MacroExecutor>();
        builder.Services.AddSingleton<IActionExecutor, OpenUrlsExecutor>();

        builder.Services
            .AddAuthentication(DeviceAuthenticationHandler.SchemeName)
            .AddScheme<AuthenticationSchemeOptions, DeviceAuthenticationHandler>(
                DeviceAuthenticationHandler.SchemeName,
                _ => { });
        builder.Services.AddAuthorization(opts =>
        {
            opts.AddPolicy("LocalAdminOrDevice", policy =>
                policy.RequireAssertion(ctx =>
                {
                    if (ctx.User.Identity?.IsAuthenticated == true)
                        return true;

                    if (ctx.Resource is HttpContext http)
                    {
                        var remoteIp = http.Connection.RemoteIpAddress;
                        return remoteIp is null || IPAddress.IsLoopback(remoteIp);
                    }

                    return false;
                }));
        });

        builder.Services.AddSingleton<IDashboardHostContext, DesktopDashboardHostContext>();
        builder.Services.AddPersonalDeckWebDashboard();

        builder.Services.ConfigureHttpJsonOptions(opts =>
        {
            opts.SerializerOptions.TypeInfoResolverChain.Insert(0, ContractsJsonContext.Default);
        });

        builder.Services
            .AddSignalR(opts =>
            {
                opts.EnableDetailedErrors = false;
                opts.KeepAliveInterval = TimeSpan.FromSeconds(10);
                opts.ClientTimeoutInterval = TimeSpan.FromSeconds(30);
                opts.MaximumReceiveMessageSize = 64 * 1024; // 64 KB cap
            })
            .AddMessagePackProtocol();

        if (!builder.Environment.IsEnvironment("Testing"))
        {
            var tempOpts = builder.Configuration
                .GetSection(DesktopAgentOptions.SectionName)
                .Get<DesktopAgentOptions>() ?? new DesktopAgentOptions();

            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                kestrel.Limits.MaxConcurrentConnections = tempOpts.MaxConcurrentConnections;
                kestrel.Limits.MaxConcurrentUpgradedConnections = tempOpts.MaxConcurrentConnections;
                kestrel.Limits.MaxRequestBodySize = 1024 * 1024; // 1 MB
                kestrel.Limits.KeepAliveTimeout = TimeSpan.FromMinutes(2);
                kestrel.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(15);

                var bindIp = tempOpts.BindAllInterfaces ? IPAddress.Any : IPAddress.Loopback;
                kestrel.Listen(bindIp, tempOpts.Port, listenOpts =>
                {
                    var identity = HostIdentityAndCertProvider.LoadOrCreate(
                        tempOpts.DataDirectory, tempOpts.HostId, tempOpts.HostName);
                    listenOpts.UseHttps(identity.Certificate);
                });
            });
        }
    }
}
