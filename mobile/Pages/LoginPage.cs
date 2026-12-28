namespace Toir.Mobile.Pages;

/// <summary>Первый вход по паролю, следующие по отпечатку или лицу.</summary>
public class LoginPage : BasePage
{
    private readonly Entry _server = new() { Text = App.Server, Keyboard = Keyboard.Url };
    private readonly Entry _email = new() { Placeholder = "Email", Keyboard = Keyboard.Email };
    private readonly Entry _password = new() { Placeholder = "Пароль", IsPassword = true };

    public LoginPage(bool hasSession)
    {
        Title = "ТОиР АО «ПМЗ»";
        var form = new VerticalStackLayout
        {
            Padding = 24, Spacing = 12, VerticalOptions = LayoutOptions.End,
            Children = { new Label { Text = "Сервер" }, _server, _email, _password, BigButton("Войти", () => RunAsync(LoginAsync)) }
        };
        if (hasSession) form.Children.Add(BigButton("Войти по отпечатку", UnlockAsync, Colors.SlateGray));
        Content = new ScrollView { Content = form };
        if (hasSession) Loaded += async (_, _) => await UnlockAsync();
    }

    private async Task LoginAsync()
    {
        App.Server = _server.Text.Trim();
        await App.Api.LoginAsync(_email.Text?.Trim() ?? "", _password.Text ?? "");
        await OpenAsync();
    }

    private async Task UnlockAsync()
    {
        if (await Device.CheckBiometricAsync()) await OpenAsync();
    }

    private async Task OpenAsync()
    {
        await Device.RequestNotificationsAsync();
        Window.Page = new NavigationPage(new RequestsPage());
    }
}
