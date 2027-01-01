using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace ComicViewer;

public class App : Application
{
    [STAThread]
    public static int Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize(){
        RequestedThemeVariant=ThemeVariant.Dark;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted(){
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop){
            var window=new Reader();
            desktop.MainWindow=window;
            if(desktop.Args?.Contains("--self-test")==true)
                window.Opened+=async (_,_)=>desktop.Shutdown(await window.Test());
            else
                window.Opened+=(_,_)=>window.ResumeLast();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
