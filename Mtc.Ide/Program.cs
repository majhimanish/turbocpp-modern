using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Themes.Simple;
namespace Mtc.Ide;

public class App : Application
{
    public override void Initialize() => Styles.Add(new SimpleTheme());
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime d)
        {
            var v = new IdeView(); bool closing = false;
            var w = new Window { Title = "Modern Turbo C++", Width = 1000, Height = 680, MinWidth = 720, MinHeight = 320, Content = v, WindowStartupLocation = WindowStartupLocation.CenterScreen, Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://ModernTurboCpp/icon.ico"))) };
            w.Opened += (_, _) => { v.Focus(); v.Start(d.Args?.FirstOrDefault(File.Exists)); };
            w.Activated += (_, _) => v.Focus();
            w.Closing += (_, e) => { if (closing || !v.Dirty) return; e.Cancel = true; v.Guard(() => { closing = true; w.Close(); }); };
            // On a Mac, Finder sends files to open as events instead of arguments.
            if (this.TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime act)
                act.Activated += (_, e) => { if (e is FileActivatedEventArgs { Files: [var f, ..] } && Avalonia.Platform.Storage.StorageProviderExtensions.TryGetLocalPath(f) is { } p) v.Guard(() => v.Open(p)); };
            d.MainWindow = w;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Lets the Windows installer see that the app is open.
        using var open = OperatingSystem.IsWindows() ? new Mutex(false, "ModernTurboCppIsOpen") : null;
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
