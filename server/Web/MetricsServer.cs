using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.AspNetCore.Server.Kestrel.Transport.Sockets;
using Microsoft.Extensions.DependencyInjection;

namespace Sd2MetricsTray;

internal static class MetricsServer
{
    public static WebApplication Create(Settings settings, MetricsStore store)
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.UseKestrelCore();
        builder.Services.Configure<SocketTransportOptions>(o => o.IOQueueCount = 1);
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxConcurrentConnections = 32;
            options.Limits.MaxRequestBodySize = 0;
            options.Limits.MaxRequestLineSize = 4096;
            options.Limits.MaxRequestHeadersTotalSize = 16384;
            options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(5);
            options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(15);
            options.Listen(IPAddress.Parse(settings.ListenAddress), settings.Port,
                endpoint => endpoint.Protocols = HttpProtocols.Http1);
        });

        var app = builder.Build();
        app.Run(context =>
        {
            var request = context.Request;
            var response = context.Response;
            if (request.Path != "/metrics" && request.Path != "/metrics/")
            {
                response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }
            if (!HttpMethods.IsGet(request.Method))
            {
                response.StatusCode = StatusCodes.Status405MethodNotAllowed;
                response.Headers.Allow = "GET";
                return Task.CompletedTask;
            }

            string? name = null;
            if (settings.EnableNetworkMetrics)
            {
                name = request.QueryString.HasValue ? request.Query["iface"].FirstOrDefault() : null;
                if (string.IsNullOrWhiteSpace(name)) name = settings.DefaultInterface;
            }
            var json = store.Read(name);
            response.ContentType = "application/json; charset=utf-8";
            response.ContentLength = json.Length;
            response.Headers.CacheControl = "no-store";
            return response.Body.WriteAsync(json.AsMemory(), context.RequestAborted).AsTask();
        });
        return app;
    }
}
