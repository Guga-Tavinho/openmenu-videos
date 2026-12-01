using System.Windows;

namespace GDMENUCardManager
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            LocalizationHooks.Install();
            base.OnStartup(e);
        }
    }
}
