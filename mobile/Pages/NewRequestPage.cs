using Toir.Contracts;

namespace Toir.Mobile.Pages;

/// <summary>Аварийная заявка: код оборудования, фото, пара слов. Координаты добавляются сами.</summary>
public class NewRequestPage : BasePage
{
    internal record Item(EquipmentDto E)
    {
        public string Title => $"{E.InventoryNumber} {E.Name}";
    }

    private readonly Picker _equipment = new() { Title = "Оборудование", FontSize = 17 };
    private readonly Editor _text = new() { Placeholder = "Что случилось?", HeightRequest = 120 };
    private readonly Image _preview = new() { HeightRequest = 160, IsVisible = false };
    private readonly Task<Location?> _location = LocateAsync();
    private readonly Guid _clientId = Guid.NewGuid();
    private byte[]? _photo;

    public NewRequestPage()
    {
        Title = "Авария";
        _equipment.ItemDisplayBinding = Binding.Create(static (Item i) => i.Title);
        var form = new VerticalStackLayout { Padding = 16, Spacing = 12, Children = { _equipment, _text, _preview } };
        var buttons = new VerticalStackLayout
        {
            Padding = 12, Spacing = 8,
            Children =
            {
                BigButton("Сканировать код", ScanAsync, Colors.SlateGray),
                BigButton("Сделать фото", () => RunAsync(TakePhotoAsync), Colors.SlateGray),
                BigButton("Отправить", () => RunAsync(SendAsync), Danger)
            }
        };
        var grid = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(new ScrollView { Content = form }, 0, 0);
        grid.Add(buttons, 0, 1);
        Content = grid;
        Loaded += async (_, _) => await RunAsync(async () =>
            _equipment.ItemsSource ??= (await App.Sync.GetAsync<Paged<EquipmentDto>>("equipment", "equipment?size=500"))?.Items.ConvertAll(e => new Item(e)) ?? []);
    }

    private async Task ScanAsync()
    {
        if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted) return;
        await Navigation.PushAsync(new ScanPage(async code =>
        {
            await Navigation.PopAsync();
            var found = (_equipment.ItemsSource as List<Item>)?.Find(i => i.E.InventoryNumber.Equals(code.Trim(), StringComparison.OrdinalIgnoreCase));
            if (found is null) await DisplayAlert("Не найдено", $"Оборудования с кодом «{code}» нет в вашем цехе", "OK");
            else _equipment.SelectedItem = found;
        }));
    }

    private async Task TakePhotoAsync()
    {
        if (await MediaPicker.Default.CapturePhotoAsync() is not { } file) return;
        await using var stream = await file.OpenReadAsync();
        // снимок камеры бывает больше лимита в 5 МБ, поэтому уменьшаем
        using var image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(stream);
        using var small = image.Downsize(1600, true);
        _photo = await small.AsBytesAsync(ImageFormat.Jpeg, 0.8f);
        _preview.Source = ImageSource.FromStream(() => new MemoryStream(_photo));
        _preview.IsVisible = true;
    }

    private async Task SendAsync()
    {
        if (_equipment.SelectedItem is not Item { E: var e } || (_text.Text?.Trim().Length ?? 0) < 5)
        {
            await DisplayAlert("Не заполнено", "Выберите оборудование и опишите неисправность", "OK");
            return;
        }
        var location = await _location;
        await PostAsync($"Авария {e.InventoryNumber}", "requests",
            new RequestInput(e.Id, "emergency", "TP", "high", _text.Text!.Trim(), null, null, location?.Latitude, location?.Longitude, _clientId), _photo);
        await Navigation.PopAsync();
    }

    /// <summary>Без разрешения или сигнала заявка уходит без координат.</summary>
    private static async Task<Location?> LocateAsync()
    {
        try
        {
            if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted) return null;
            return await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(10)))
                ?? await Geolocation.Default.GetLastKnownLocationAsync();
        }
        catch (Exception) { return null; }
    }
}
