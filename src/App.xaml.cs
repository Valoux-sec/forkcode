using System.Windows;
using ForkCode.Controls;
using ForkCode.Services;
using ForkCode.Themes;

namespace ForkCode;

public partial class App : Application
{
    private void App_Startup(object sender, StartupEventArgs e)
    {
        // `ForkCode.exe --export-icon yol.ico` → logodan ikon üret ve çık
        int i = Array.IndexOf(e.Args, "--export-icon");
        if (i >= 0 && i + 1 < e.Args.Length)
        {
            LogoView.ExportIco(e.Args[i + 1]);
            Shutdown();
            return;
        }

        var settings = AppSettings.Instance;
        L.Init(settings.Language);
        ThemeManager.Apply(settings.Theme);
        Anim.Enabled = settings.Animations;
        SmoothScroll.Register();
        new MainWindow().Show();
    }
}
