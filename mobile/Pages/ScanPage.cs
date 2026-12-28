using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace Toir.Mobile.Pages;

/// <summary>Камера: QR-коды и штрих-коды с инвентарным номером.</summary>
public class ScanPage : BasePage
{
    private bool _done;

    public ScanPage(Func<string, Task> onFound)
    {
        Title = "Наведите на код";
        var camera = new CameraBarcodeReaderView
        {
            Options = new BarcodeReaderOptions { Formats = BarcodeFormats.OneDimensional | BarcodeFormats.TwoDimensional, AutoRotate = true }
        };
        camera.BarcodesDetected += (_, e) => Dispatcher.Dispatch(async () =>
        {
            if (_done || e.Results.FirstOrDefault()?.Value is not { Length: > 0 } code) return;
            _done = true;
            camera.IsDetecting = false;
            await onFound(code);
        });
        Content = camera;
    }
}
