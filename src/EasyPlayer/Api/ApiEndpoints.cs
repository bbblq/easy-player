using System.Reflection;
using EasyPlayer.Audio;
using EasyPlayer.Models;
using EasyPlayer.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.FileProviders;

namespace EasyPlayer.Api;

public static class ApiEndpoints
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".flac", ".m4a", ".aac", ".wma"
    };

    public static Func<Task<string[]>>? LocalFilePicker { get; set; }

    public static void ConfigureApp(
        WebApplication app,
        AudioEngine engine,
        ConfigStore configStore,
        LanNetworkService lanService,
        PinAuthService pinAuth,
        WebSocketHub wsHub)
    {
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(15)
        });

        // PIN gate middleware for remote API/WebSocket calls
        app.Use(async (ctx, next) =>
        {
            string path = ctx.Request.Path.Value ?? string.Empty;
            bool isProtected =
                (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
                 !path.StartsWith("/api/auth/", StringComparison.OrdinalIgnoreCase)) ||
                path.Equals("/ws", StringComparison.OrdinalIgnoreCase);

            if (isProtected && !pinAuth.IsAuthorized(ctx, configStore.Current))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await ctx.Response.WriteAsJsonAsync(new { error = "PIN authentication required" });
                return;
            }

            await next();
        });

        AppStateDto BuildState(bool isLoopback)
        {
            var cfg = configStore.Current;
            var lanInfo = lanService.GetLanInfo(cfg, includePinSecret: isLoopback);
            return engine.GetState(lanInfo);
        }

        // --- Auth endpoints ---
        app.MapGet("/api/auth/status", (HttpContext ctx) =>
        {
            var cfg = configStore.Current;
            bool isLoopback = PinAuthService.IsLoopback(ctx);
            bool authorized = pinAuth.IsAuthorized(ctx, cfg);
            return Results.Ok(new
            {
                pinRequired = cfg.PinEnabled && !isLoopback,
                authorized,
                isLoopback
            });
        });

        app.MapPost("/api/auth/verify", (HttpContext ctx, VerifyPinRequest req) =>
        {
            var cfg = configStore.Current;
            string? token = pinAuth.VerifyPinAndIssueToken(req.Pin, cfg);
            if (token == null)
            {
                return Results.Json(new { error = "PIN 码错误" }, statusCode: StatusCodes.Status401Unauthorized);
            }

            ctx.Response.Cookies.Append("ep_token", token, new CookieOptions
            {
                HttpOnly = false,
                SameSite = SameSiteMode.Lax,
                Path = "/"
            });
            return Results.Ok(new { token });
        });

        // --- State & Devices ---
        app.MapGet("/api/state", (HttpContext ctx) =>
        {
            return Results.Ok(BuildState(PinAuthService.IsLoopback(ctx)));
        });

        app.MapGet("/api/devices", () => Results.Ok(engine.GetDevices()));

        app.MapPost("/api/devices/refresh", () => Results.Ok(engine.RefreshDevices()));

        app.MapPost("/api/device", (SwitchDeviceRequest req) =>
        {
            bool ok = engine.SwitchDevice(req.DeviceId, req.DeviceName);
            return ok ? Results.Ok(new { ok = true }) : Results.NotFound(new { error = "未找到指定的输出设备" });
        });

        app.MapPost("/api/fade-duration", (FadeDurationRequest req) =>
        {
            engine.FadeDuration = req.FadeDuration;
            return Results.Ok(new { fadeDuration = engine.FadeDuration });
        });

        // --- Track addition & upload ---
        app.MapPost("/api/tracks/add-paths", (HttpContext ctx, AddPathsRequest req) =>
        {
            if (!PinAuthService.IsLoopback(ctx))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            var valid = (req.Paths ?? new())
                .Where(p => !string.IsNullOrWhiteSpace(p) &&
                            SupportedExtensions.Contains(Path.GetExtension(p)) &&
                            File.Exists(p))
                .ToList();

            var added = engine.AddTracks(valid, isUploaded: false);
            return Results.Ok(new { added });
        });

        app.MapPost("/api/local/pick-files", async (HttpContext ctx) =>
        {
            if (!PinAuthService.IsLoopback(ctx))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            if (LocalFilePicker == null)
                return Results.BadRequest(new { error = "当前为无界面模式，请使用上传或路径接口添加歌曲" });

            string[] picked = await LocalFilePicker();
            var added = engine.AddTracks(picked, isUploaded: false);
            return Results.Ok(new { added });
        });

        app.MapPost("/api/tracks/upload", async (HttpContext ctx) =>
        {
            var maxFeature = ctx.Features.Get<IHttpMaxRequestBodySizeFeature>();
            if (maxFeature != null)
                maxFeature.MaxRequestBodySize = 250L * 1024 * 1024;

            if (!ctx.Request.HasFormContentType)
                return Results.BadRequest(new { error = "请使用 multipart/form-data 上传音频文件" });

            var form = await ctx.Request.ReadFormAsync();
            if (form.Files.Count == 0)
                return Results.BadRequest(new { error = "未检测到上传文件" });

            Directory.CreateDirectory(configStore.UploadsDirectory);
            var savedPaths = new List<string>();

            foreach (var file in form.Files)
            {
                string safeName = Path.GetFileName(file.FileName);
                string ext = Path.GetExtension(safeName);
                if (string.IsNullOrWhiteSpace(safeName) || !SupportedExtensions.Contains(ext))
                    continue;

                string targetPath = GetUniqueUploadPath(configStore.UploadsDirectory, safeName);
                await using (var fs = File.Create(targetPath))
                {
                    await file.CopyToAsync(fs);
                }
                savedPaths.Add(targetPath);
            }

            if (savedPaths.Count == 0)
                return Results.BadRequest(new { error = "没有受支持的音频格式 (mp3/wav/ogg/flac/m4a/aac/wma)" });

            var added = engine.AddTracks(savedPaths, isUploaded: true);
            return Results.Ok(new { added });
        }).DisableAntiforgery();

        // --- Track actions ---
        app.MapPost("/api/tracks/reorder", (ReorderTracksRequest req) =>
        {
            bool ok = engine.ReorderTracks(req.OrderedIds ?? new());
            return ok ? Results.Ok(new { ok = true }) : Results.BadRequest(new { error = "无效排序列表" });
        });

        app.MapDelete("/api/tracks/{id}", (string id) =>
        {
            bool ok = engine.RemoveTrack(id);
            return ok ? Results.Ok(new { ok = true }) : Results.NotFound();
        });

        app.MapPost("/api/tracks/{id}/play", (string id) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Play();
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/pause", (string id) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Pause();
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/toggle", (string id) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.TogglePlay();
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/stop", (string id) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.StopInstant();
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/fade-out", (string id) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.StartFadeOut(engine.FadeDuration);
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/seek", (string id, SeekRequest req) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Seek(req.PositionMs, req.AutoPlay);
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/volume", (string id, VolumeRequest req) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Volume = req.Volume;
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/loop", (string id, LoopRequest req) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Loop = req.Loop;
            return Results.Ok(t.ToDto());
        });

        app.MapPost("/api/tracks/{id}/boost", (string id, BoostRequest req) =>
        {
            var t = engine.GetTrack(id);
            if (t == null) return Results.NotFound();
            t.Boost = req.Boost;
            return Results.Ok(t.ToDto());
        });

        // --- Master actions ---
        app.MapPost("/api/master/fade-all", () =>
        {
            engine.FadeAll();
            return Results.Ok(new { ok = true });
        });

        app.MapPost("/api/master/kill-all", () =>
        {
            engine.KillAll();
            return Results.Ok(new { ok = true });
        });

        // --- LAN Settings ---
        app.MapPost("/api/settings/lan", (HttpContext ctx, LanSettingsRequest req) =>
        {
            if (!PinAuthService.IsLoopback(ctx))
                return Results.StatusCode(StatusCodes.Status403Forbidden);

            bool pinChanged = false;
            configStore.SaveNow(cfg =>
            {
                if (cfg.PinEnabled != req.PinEnabled)
                    pinChanged = true;

                cfg.PinEnabled = req.PinEnabled;

                if (!string.IsNullOrWhiteSpace(req.PinCode))
                {
                    string cleaned = req.PinCode.Trim();
                    if (!string.Equals(cfg.PinCode, cleaned, StringComparison.Ordinal))
                        pinChanged = true;
                    cfg.PinCode = cleaned;
                }

                if (req.LanPort is >= 1024 and <= 65535)
                {
                    cfg.LanPort = req.LanPort.Value;
                }
            });

            if (pinChanged)
            {
                pinAuth.ClearAllTokens();
            }

            wsHub.BroadcastState(BuildState);
            return Results.Ok(lanService.GetLanInfo(configStore.Current, includePinSecret: true));
        });

        // --- WebSocket endpoint ---
        app.Map("/ws", async (HttpContext ctx) =>
        {
            if (!ctx.WebSockets.IsWebSocketRequest)
            {
                ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }
            await wsHub.HandleClientAsync(ctx, BuildState);
        });

        // --- Static files & SPA fallback ---
        IFileProvider? staticProvider = CreateStaticFileProvider();
        if (staticProvider != null)
        {
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = staticProvider });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = staticProvider });

            app.MapFallback(async (HttpContext ctx) =>
            {
                if (ctx.Request.Path.StartsWithSegments("/api") || ctx.Request.Path.StartsWithSegments("/ws"))
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                var indexFile = staticProvider.GetFileInfo("index.html");
                if (!indexFile.Exists)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }

                ctx.Response.ContentType = "text/html; charset=utf-8";
                await using var stream = indexFile.CreateReadStream();
                await stream.CopyToAsync(ctx.Response.Body);
            });
        }
    }

    private static IFileProvider? CreateStaticFileProvider()
    {
        string diskWwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
        string devWwwroot = Path.Combine(Directory.GetCurrentDirectory(), "src", "EasyPlayer", "wwwroot");

        if (Directory.Exists(devWwwroot) && File.Exists(Path.Combine(devWwwroot, "index.html")))
            return new PhysicalFileProvider(devWwwroot);

        if (Directory.Exists(diskWwwroot) && File.Exists(Path.Combine(diskWwwroot, "index.html")))
            return new PhysicalFileProvider(diskWwwroot);

        try
        {
            var embedded = new ManifestEmbeddedFileProvider(Assembly.GetExecutingAssembly(), "wwwroot");
            if (embedded.GetFileInfo("index.html").Exists)
                return embedded;
        }
        catch
        {
            // Manifest may not exist until frontend is built into wwwroot
        }

        return null;
    }

    private static string GetUniqueUploadPath(string dir, string fileName)
    {
        string target = Path.Combine(dir, fileName);
        if (!File.Exists(target))
            return target;

        string stem = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        int i = 1;
        while (true)
        {
            string candidate = Path.Combine(dir, $"{stem}_{i}{ext}");
            if (!File.Exists(candidate))
                return candidate;
            i++;
        }
    }
}
