using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Toir.Desktop.Services;
using Toir.Desktop.ViewModels;

namespace Toir.Desktop.Views;

public partial class MainWindow : Window
{
    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = ["*.csv"] };
    private static readonly FilePickerFileType Excel = new("Excel") { Patterns = ["*.xlsx"] };

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Vm.NotificationRequested += (title, text) =>
        {
            if (TryGetPlatformHandle() is { } handle) _ = WindowsShell.NotifyAsync(handle.Handle, title, text);
        };
        // крестик сворачивает в трей, выход через меню значка
        Closing += (_, e) =>
        {
            if (App.Exiting || e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown) return;
            e.Cancel = true;
            Hide();
        };
    }

    private MainViewModel Vm => (MainViewModel)DataContext!;

    private async void OnExport(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "oborudovanie", DefaultExtension = "csv", FileTypeChoices = [Csv, Excel] });
        if (file?.TryGetLocalPath() is { } path) await Vm.ExportAsync(path);
    }

    private async void OnImport(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [new FilePickerFileType("CSV и Excel") { Patterns = ["*.csv", "*.xlsx"] }] });
        if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) await Vm.ImportAsync(path);
    }

    private async void OnDownload(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = Vm.ReportFileName });
        if (file?.TryGetLocalPath() is { } path) await Vm.DownloadReportAsync(path);
    }
}
