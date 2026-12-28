using Toir.Contracts;

namespace Toir.Mobile.Pages;

/// <summary>Заявка: главное действие одной кнопкой внизу.</summary>
public class RequestPage : BasePage
{
    public RequestPage(RequestDto r)
    {
        Title = r.Number;
        var info = new VerticalStackLayout { Padding = 16, Spacing = 8 };
        void Line(string name, string? value)
        {
            if (string.IsNullOrEmpty(value)) return;
            info.Children.Add(new Label { Text = name, TextColor = Colors.Gray, FontSize = 13 });
            info.Children.Add(new Label { Text = value, FontSize = 16 });
        }
        Line("Оборудование", $"{r.InventoryNumber} {r.Equipment}");
        Line("Статус", $"{Labels.Of(r.Status)}, приоритет {Labels.Of(r.Priority).ToLower()}");
        Line("Описание", r.Description);
        Line("Причина", r.Cause);
        Line("Создал", $"{r.CreatedBy}, {r.CreatedAt.ToLocalTime():dd.MM.yyyy HH:mm}");
        Line("Отчёт", r.Report);

        var actions = new VerticalStackLayout { Padding = 12, Spacing = 8 };
        var role = App.Api.User?.Role;
        if (role is Roles.Foreman or Roles.Worker && r.Status is RequestStatus.Assigned or RequestStatus.Waiting)
            actions.Children.Add(BigButton("Начать работы", () => DoAsync($"Начать {r.Number}", $"requests/{r.Id}/start")));
        if (role == Roles.Foreman && r.Status == RequestStatus.InProgress)
            actions.Children.Add(BigButton("Завершить работы", async () =>
            {
                var report = await DisplayPromptAsync("Отчёт", "Что сделано?", "Завершить", "Отмена", maxLength: 4000);
                if (report?.Trim().Length >= 5)
                    await DoAsync($"Завершить {r.Number}", $"requests/{r.Id}/complete", new CompleteInput(report, DateTimeOffset.Now));
                else if (report is not null) await DisplayAlert("Отчёт", "Опишите работы подробнее", "OK");
            }));
        if (role is Roles.Master or Roles.RmsHead or Roles.ChiefEngineer && r.Status == RequestStatus.Done)
            actions.Children.Add(BigButton("Закрыть заявку", () => DoAsync($"Закрыть {r.Number}", $"requests/{r.Id}/close")));

        var grid = new Grid { RowDefinitions = [new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(new ScrollView { Content = info }, 0, 0);
        grid.Add(actions, 0, 1);
        Content = grid;
    }

    private Task DoAsync(string title, string path, object? body = null) => RunAsync(async () =>
    {
        await PostAsync(title, path, body);
        await Navigation.PopAsync();
    });
}
