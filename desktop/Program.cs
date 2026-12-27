using System;
using System.Threading;
using System.Windows.Forms;
using CodexModelManager.Backend;

namespace CodexModelManager
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var options = AppOptions.Parse(args);
            if (options.GatewayOnly)
            {
                RunGatewayOnly(options);
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (sender, eventArgs) =>
            {
                MessageBox.Show(
                    eventArgs.Exception.Message,
                    "Codex 模型管理",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            };
            AppDomain.CurrentDomain.UnhandledException += (sender, eventArgs) =>
            {
                var exception = eventArgs.ExceptionObject as Exception;
                if (exception != null)
                {
                    MessageBox.Show(exception.Message, "Codex 模型管理", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };
            Application.Run(new MainForm(AppOptions.Parse(args)));
        }

        /// <summary>Headless mode used by the Windows start-up entry: only the gateway runs.</summary>
        private static void RunGatewayOnly(AppOptions options)
        {
            bool created;
            using (var mutex = new Mutex(true, @"Local\CodexModelManagerGateway", out created))
            {
                if (!created) return;
                var store = new CodexStore(options.CodexHome);
                if (!store.StartGatewayFromSettings()) return;
                Application.Run();
            }
        }
    }
}
