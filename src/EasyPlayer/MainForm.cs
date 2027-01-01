using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using EasyPlayer.Api;
using EasyPlayer.Audio;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace EasyPlayer;

public sealed class MainForm : Form
{
    private readonly int _port;
    private readonly AudioEngine _engine;
    private readonly WebView2 _webView;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public MainForm(int port, AudioEngine engine)
    {
        _port = port;
        _engine = engine;

        Text = "EasyPlayer";
        Width = 1260;
        Height = 840;
        MinimumSize = new Size(760, 560);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(14, 17, 22);

        LoadAppIcon();
        EnableDarkTitleBar();

        _webView = new WebView2
        {
            Dock = DockStyle.Fill,
            DefaultBackgroundColor = Color.FromArgb(14, 17, 22)
        };
        Controls.Add(_webView);

        ApiEndpoints.LocalFilePicker = PickAudioFilesAsync;

        Load += async (_, _) => await InitializeWebViewAsync();
        FormClosed += (_, _) =>
        {
            ApiEndpoints.LocalFilePicker = null;
        };
    }

    private void LoadAppIcon()
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("EasyPlayer.assets.icon.ico");
            if (stream != null)
            {
                Icon = new Icon(stream);
            }
        }
        catch
        {
            // Ignore icon load failure
        }
    }

    private void EnableDarkTitleBar()
    {
        try
        {
            int useDark = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref useDark, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(Handle, 19, ref useDark, sizeof(int));
            }
        }
        catch
        {
            // Older Windows builds may ignore DWM dark mode attribute
        }
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            string userDataFolder = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "EasyPlayer",
                "WebView2"
            );
            Directory.CreateDirectory(userDataFolder);

            var env = await CoreWebView2Environment.CreateAsync(null, userDataFolder);
            await _webView.EnsureCoreWebView2Async(env);

            _webView.CoreWebView2.Settings.AreDefaultScriptDialogsEnabled = true;
            _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;

            _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
            _webView.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                try
                {
                    Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true });
                }
                catch
                {
                }
            };

            _webView.Source = new Uri($"http://127.0.0.1:{_port}/");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"WebView2 初始化失败：{ex.Message}\n\n已为你打开默认浏览器控制面板：http://127.0.0.1:{_port}/",
                "EasyPlayer",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            try
            {
                Process.Start(new ProcessStartInfo($"http://127.0.0.1:{_port}/") { UseShellExecute = true });
            }
            catch
            {
            }
        }
    }

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            string message = e.TryGetWebMessageAsString();
            if (!string.Equals(message, "drop-files", StringComparison.Ordinal))
                return;

            var paths = new List<string>();
            if (e.AdditionalObjects != null)
            {
                foreach (var obj in e.AdditionalObjects)
                {
                    if (obj is CoreWebView2File file && !string.IsNullOrWhiteSpace(file.Path))
                    {
                        paths.Add(file.Path);
                    }
                }
            }

            if (paths.Count > 0)
            {
                _engine.AddTracks(paths, isUploaded: false);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"WebMessage drop-files error: {ex.Message}");
        }
    }

    private Task<string[]> PickAudioFilesAsync()
    {
        var tcs = new TaskCompletionSource<string[]>();

        if (IsDisposed)
        {
            tcs.SetResult(Array.Empty<string>());
            return tcs.Task;
        }

        BeginInvoke(() =>
        {
            try
            {
                using var dlg = new OpenFileDialog
                {
                    Title = "选择音频文件",
                    Multiselect = true,
                    Filter = "音频文件 (*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac;*.wma)|*.mp3;*.wav;*.ogg;*.flac;*.m4a;*.aac;*.wma|所有文件 (*.*)|*.*"
                };

                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    tcs.SetResult(dlg.FileNames);
                }
                else
                {
                    tcs.SetResult(Array.Empty<string>());
                }
            }
            catch
            {
                tcs.SetResult(Array.Empty<string>());
            }
        });

        return tcs.Task;
    }
}
