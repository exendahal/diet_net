using System.Linq;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using DietNet.Services;
using DietNet.ViewModels;
using DietNet.Views;

namespace DietNet;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Avalonia's default DataAnnotations validation plugin duplicates the
            // one CommunityToolkit.Mvvm provides; remove it to avoid double errors.
            DisableAvaloniaDataAnnotationValidation();

            var window = new MainWindow();
            var dialogService = new DialogService(window);
            var scanner = new StorageScannerService();

            var mainViewModel = new MainViewModel(
                new DotnetLocatorService(),
                scanner,
                new DotnetCliService(),
                new ElevationService(),
                dialogService,
                new ExternalCacheService(scanner),
                new UpdateService(),
                new SdkUninstallService());

            window.DataContext = mainViewModel;
            desktop.MainWindow = window;

            window.Opened += async (_, _) => await mainViewModel.InitializeAsync();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void DisableAvaloniaDataAnnotationValidation()
    {
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
