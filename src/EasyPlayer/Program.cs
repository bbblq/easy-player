using System.Net;
using System.Net.Sockets;
using EasyPlayer;
using EasyPlayer.Api;
using EasyPlayer.Audio;
using EasyPlayer.Services;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool headless = args.Any(a => string.Equals(a, "--headless", StringComparison.OrdinalIgnoreCase));
        int? overridePort = ParsePortArg(args);

        using var configStore = new ConfigStore();
        var initialConfig = configStore.Load();

        int desiredPort = overridePort ?? initialConfig.LanPort;
        int actualPort = FindAvailablePort(desiredPort);

        var lanService = new LanNetworkService { ActivePort = actualPort };
        var pinAuth = new PinAuthService();
        using var wsHub = new WebSocketHub();
        using var engine = new AudioEngine();

        engine.LoadFromConfig(initialConfig);

        engine.StateChanged += () =>
        {
            configStore.Update(cfg => engine.ApplyToConfig(cfg));
            wsHub.BroadcastState(isLoopback =>
            {
                var cfg = configStore.Current;
                return engine.GetState(lanService.GetLanInfo(cfg, includePinSecret: isLoopback));
            });
        };

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = Array.Empty<string>(),
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Any, actualPort);
            options.Limits.MaxRequestBodySize = 250L * 1024 * 1024;
        });

        var app = builder.Build();
        ApiEndpoints.ConfigureApp(app, engine, configStore, lanService, pinAuth, wsHub);

        app.StartAsync().GetAwaiter().GetResult();
        wsHub.StartTickLoop(engine);

        if (headless)
        {
            var lan = lanService.GetLanInfo(configStore.Current, includePinSecret: true);
            Console.WriteLine($"EasyPlayer headless server listening on http://127.0.0.1:{actualPort}");
            Console.WriteLine($"LAN URL: {lan.PrimaryUrl}");

            using var exitEvent = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                exitEvent.Set();
            };
            AppDomain.CurrentDomain.ProcessExit += (_, _) => exitEvent.Set();
            exitEvent.Wait();
        }
        else
        {
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(actualPort, engine));
        }

        configStore.SaveNow(cfg => engine.ApplyToConfig(cfg));
        try
        {
            app.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
        }
        catch
        {
        }
        app.DisposeAsync().AsTask().GetAwaiter().GetResult();
    }

    private static int? ParsePortArg(string[] args)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--port", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[i + 1], out int p) &&
                p is >= 1024 and <= 65535)
            {
                return p;
            }
        }
        return null;
    }

    private static int FindAvailablePort(int startPort)
    {
        for (int offset = 0; offset <= 20; offset++)
        {
            int candidate = startPort + offset;
            if (candidate > 65535) break;
            try
            {
                using var listener = new TcpListener(IPAddress.Any, candidate);
                listener.Start();
                listener.Stop();
                return candidate;
            }
            catch (SocketException)
            {
            }
        }
        return startPort;
    }
}
