using Toir.Client;

namespace Toir.Mobile.Pages;

public abstract class BasePage : ContentPage
{
    protected static readonly Color Accent = Color.FromArgb("#2563a8");
    protected static readonly Color Danger = Color.FromArgb("#b3261e");

    /// <summary>Крупная кнопка: по ней легко попасть большим пальцем.</summary>
    protected static Button BigButton(string text, Func<Task> action, Color? color = null)
    {
        var b = new Button { Text = text, HeightRequest = 56, FontSize = 17, BackgroundColor = color ?? Accent, TextColor = Colors.White };
        b.Clicked += async (_, _) =>
        {
            b.IsEnabled = false;   // защита от двойного нажатия
            await action();
            b.IsEnabled = true;
        };
        return b;
    }

    protected async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (ApiException e) { await DisplayAlert("Ошибка", e.Message, "OK"); }
        catch (Exception e) when (ApiClient.IsOffline(e)) { await DisplayAlert("Нет связи", "Проверьте подключение к серверу", "OK"); }
        catch (Exception e) when (e is PermissionException or FeatureNotSupportedException or FeatureNotEnabledException)
        {
            await DisplayAlert("Недоступно", "Разрешите доступ в настройках телефона", "OK");
        }
    }

    protected async Task PostAsync(string title, string path, object? body = null, byte[]? photo = null)
    {
        if (!await App.Sync.PostAsync(title, path, body, photo))
            await DisplayAlert("Нет связи", "Сохранено в черновики, отправим автоматически", "OK");
    }
}
