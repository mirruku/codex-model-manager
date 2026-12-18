using System;
using System.Threading;
using System.Windows.Forms;

namespace CodexModelManager
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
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
    }
}
