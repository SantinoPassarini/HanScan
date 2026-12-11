using HanScan.Proxy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

var host = new HostBuilder()
    .ConfigureFunctionsWebApplication()
    .ConfigureServices(services =>
    {
        var options = ProxyOptions.FromEnvironment();

        services.AddSingleton(options);
        services.AddSingleton<RequestLimiter>();
        services.AddSingleton<TranslatorClient>();
    })
    .Build();

host.Run();
