using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;
using CodexModelManager.Backend;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace CodexModelManager
{
    internal sealed class MainForm : Form
    {
        private const int DarkTitleBarAttribute = 20;
        private const int DarkTitleBarLegacyAttribute = 19;

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        private readonly AppOptions _options;
        private readonly WebView2 _webView;
        private readonly Bridge _bridge;
        private string _allowedOrigin;
        private bool _ready;

        public MainForm(AppOptions options)
        {
            _options = options;
            var store = new CodexStore(options.CodexHome);
            _bridge = new Bridge(store);
            try
            {
                store.StartGatewayFromSettings();
            }
            catch
            {
                // A busy port or a broken config must not block the window.
            }

            Text = "Codex 模型";
            AutoScaleMode = AutoScaleMode.None;
            ShowIcon = false;
            BackColor = Color.FromArgb(23, 24, 25);
            StartPosition = FormStartPosition.CenterScreen;
            var scale = SystemDpi() / 96f;
            ClientSize = new Size((int)Math.Round(1380 * scale), (int)Math.Round(920 * scale));
            MinimumSize = new Size((int)Math.Round(1020 * scale), (int)Math.Round(680 * scale));
            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = Color.FromArgb(23, 24, 25),
            };
            Controls.Add(_webView);
            Load += OnFormLoad;
        }

        private static int SystemDpi()
        {
            try
            {
                var dpi = (int)GetDpiForSystem();
                if (dpi >= 96) return dpi;
            }
            catch (EntryPointNotFoundException)
            {
                // Windows 10 builds before 1607 fall through to GDI DPI.
            }
            using (var graphics = Graphics.FromHwnd(IntPtr.Zero))
            {
                return graphics.DpiX > 0 ? (int)Math.Round(graphics.DpiX) : 96;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                var enabled = 1;
                var result = DwmSetWindowAttribute(Handle, DarkTitleBarAttribute, ref enabled, sizeof(int));
                if (result != 0)
                {
                    DwmSetWindowAttribute(Handle, DarkTitleBarLegacyAttribute, ref enabled, sizeof(int));
                }
            }
            catch
            {
                // Dark title bar support depends on the Windows version.
            }
        }

        private async void OnFormLoad(object sender, EventArgs e)
        {
            try
            {
                var userDataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CodexModelManager",
                    "WebView2");
                Directory.CreateDirectory(userDataFolder);
                var additionalArguments = string.IsNullOrWhiteSpace(_options.DebugPort)
                    ? null
                    : "--remote-debugging-port=" + _options.DebugPort;
                var environment = await CoreWebView2Environment.CreateAsync(
                    null,
                    userDataFolder,
                    new CoreWebView2EnvironmentOptions(additionalArguments));
                await _webView.EnsureCoreWebView2Async(environment);
                if (IsDisposed) return;
                var core = _webView.CoreWebView2;
                _ready = true;
                core.Settings.AreDevToolsEnabled = !string.IsNullOrWhiteSpace(_options.DebugPort);
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.IsStatusBarEnabled = false;
                core.Settings.IsZoomControlEnabled = true;
                core.Settings.AreBrowserAcceleratorKeysEnabled = true;
                core.WebMessageReceived += OnWebMessageReceived;
                core.NewWindowRequested += (source, eventArgs) => { eventArgs.Handled = true; };
                core.NavigationStarting += OnNavigationStarting;

                if (!string.IsNullOrWhiteSpace(_options.DevUrl))
                {
                    var developmentUri = new Uri(_options.DevUrl);
                    _allowedOrigin = developmentUri.GetLeftPart(UriPartial.Authority);
                    _webView.Source = developmentUri;
                }
                else
                {
                    var assetsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
                    if (!File.Exists(Path.Combine(assetsFolder, "index.html")))
                    {
                        MessageBox.Show(
                            this,
                            "找不到界面资源文件 wwwroot\\index.html。\n请重新运行构建步骤。",
                            "Codex 模型管理",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Error);
                        Close();
                        return;
                    }
                    _allowedOrigin = "https://app.local";
                    core.SetVirtualHostNameToFolderMapping(
                        "app.local",
                        assetsFolder,
                        CoreWebView2HostResourceAccessKind.Allow);
                    _webView.Source = new Uri("https://app.local/index.html" + (_options.OpenSettings ? "?settings=1" : ""));
                }
                if (!string.IsNullOrWhiteSpace(_options.CapturePath))
                {
                    core.NavigationCompleted += OnCaptureNavigationCompleted;
                }
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show(
                    this,
                    "未检测到 WebView2 运行时。\n请安装 Microsoft Edge WebView2 Runtime 后重试。",
                    "Codex 模型管理",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
            }
            catch (Exception exception)
            {
                MessageBox.Show(
                    this,
                    "无法启动界面：" + exception.Message,
                    "Codex 模型管理",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Close();
            }
        }

        private void OnNavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs eventArgs)
        {
            if (!string.IsNullOrEmpty(_allowedOrigin)
                && !eventArgs.Uri.StartsWith(_allowedOrigin, StringComparison.OrdinalIgnoreCase))
            {
                eventArgs.Cancel = true;
            }
        }

        private async void OnCaptureNavigationCompleted(object sender, CoreWebView2NavigationCompletedEventArgs eventArgs)
        {
            if (!eventArgs.IsSuccess) return;
            try
            {
                await Task.Delay(1400);
                using (var stream = File.Create(_options.CapturePath))
                {
                    await _webView.CoreWebView2.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, stream);
                }
            }
            catch (Exception exception)
            {
                try
                {
                    File.WriteAllText(_options.CapturePath + ".err", exception.ToString());
                }
                catch
                {
                    // Screenshot mode is a development aid.
                }
            }
            Close();
        }

        private void OnWebMessageReceived(object sender, CoreWebView2WebMessageReceivedEventArgs eventArgs)
        {
            if (!_ready) return;
            var response = _bridge.HandleMessage(eventArgs.WebMessageAsJson);
            _webView.CoreWebView2.PostWebMessageAsJson(response);
        }
    }
}
