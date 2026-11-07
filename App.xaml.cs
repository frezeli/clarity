using System.Windows;
using System.Windows.Threading;

namespace Clarity
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Core.Env.Init();
            DispatcherUnhandledException += OnCrash;
            base.OnStartup(e);
        }

        void OnCrash(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show("Clarity hit an unexpected error:\n\n" + e.Exception.Message, "Clarity",
                MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
