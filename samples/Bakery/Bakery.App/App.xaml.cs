using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using Wpf.Ui.Appearance;

namespace Bakery.App;

/// <summary>
/// The application. Option: <c>--home &lt;folder&gt;</c> uses this folder instead of <c>%LOCALAPPDATA%\SimpleReports.Bakery</c> for the
/// settings and the default data folder.
/// </summary>
public partial class App : Application
{
    private AppHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = Texts.German;
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = Texts.German;
        // Date pickers and bindings format with the element's language, not with the thread's culture.
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(XmlLanguage.GetLanguage("de-DE")));
        ApplicationThemeManager.ApplySystemTheme();

        int home = Array.IndexOf(e.Args, "--home");
        string folder = home >= 0 && home + 1 < e.Args.Length ? Path.GetFullPath(e.Args[home + 1])
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleReports.Bakery");

        var dialogs = new Dialogs();
        _host = new AppHost(folder, AppContext.BaseDirectory, new SystemClock(), dialogs, new ReportOutput());
        var main = new MainViewModel(_host);
        var window = new Views.MainWindow(main);
        dialogs.Host = window.DialogHost;
        MainWindow = window;
        window.Show();
        await main.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        base.OnExit(e);
    }
}
