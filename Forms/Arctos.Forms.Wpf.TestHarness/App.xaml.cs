using Arctos.Options;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Arctos.Forms.Wpf.TestHarness;

public partial class App : Application
{
    private ServiceProvider? _provider;
    public IOptionsService Options { get; private set; } = null!;
    public IMessenger Messenger { get; } = new WeakReferenceMessenger();

    private void Start(object sender, StartupEventArgs e)
    {
        if (e.Args.Contains("--verify-options"))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(OptionsChecks.Run());
            return;
        }

        _provider = new ServiceCollection()
            .AddSingleton(Messenger)
            .AddArctosOptions("Arctos Forms Harness")
            .BuildServiceProvider();
        Options = _provider.GetRequiredService<IOptionsService>();
        var initial = Options.Current;
        var theme = initial.Get<string>("appearance.theme");
        var loggingMode = initial.Get<string>("deviceLogging.mode");
        System.Diagnostics.Trace.WriteLine($"Startup theme {theme}, device logging {loggingMode}");
        MainWindow = new MainWindow();
        MainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _provider?.Dispose();
        base.OnExit(e);
    }
}
