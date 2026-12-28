using Toir.Contracts;

namespace Toir.Mobile.Pages;

/// <summary>Главный экран: открытые заявки и кнопка «Сообщить об аварии» под большим пальцем.</summary>
public class RequestsPage : BasePage
{
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.Single, EmptyView = "Открытых заявок нет" };
    private readonly RefreshView _refresh;
    private readonly Label _state = new() { Padding = new Thickness(16, 6), TextColor = Colors.Gray };

    internal record Row(RequestDto R)
    {
        public string Title => $"{R.Number} · {Labels.Of(R.Status)}";
        public string Equipment => $"{R.InventoryNumber} {R.Equipment}";
        public string Text => R.Description;
        public Color Color => R.Type == "emergency" ? Danger : Accent;
    }

    public RequestsPage()
    {
        Title = "Заявки";
        ToolbarItems.Add(new ToolbarItem("Выйти", null, async () =>
        {
            await App.Api.LogoutAsync();
            Window.Page = new NavigationPage(new LoginPage(false));
        }));

        _list.ItemTemplate = new DataTemplate(() =>
        {
            var title = new Label { FontAttributes = FontAttributes.Bold };
            title.SetBinding(Label.TextProperty, static (Row r) => r.Title);
            title.SetBinding(Label.TextColorProperty, static (Row r) => r.Color);
            var equipment = new Label();
            equipment.SetBinding(Label.TextProperty, static (Row r) => r.Equipment);
            var text = new Label { TextColor = Colors.Gray, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation };
            text.SetBinding(Label.TextProperty, static (Row r) => r.Text);
            return new VerticalStackLayout { Padding = new Thickness(16, 12), Spacing = 2, Children = { title, equipment, text } };
        });
        _list.SelectionChanged += async (_, _) =>
        {
            if (_list.SelectedItem is not Row row) return;
            _list.SelectedItem = null;
            await Navigation.PushAsync(new RequestPage(row.R));
        };
        _refresh = new RefreshView { Content = _list };
        _refresh.Refreshing += async (_, _) => await LoadAsync();

        var button = BigButton("Сообщить об аварии", () => Navigation.PushAsync(new NewRequestPage()), Danger);
        button.Margin = 12;
        var grid = new Grid { RowDefinitions = [new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto)] };
        grid.Add(_state, 0, 0);
        grid.Add(_refresh, 0, 1);
        grid.Add(button, 0, 2);
        Content = grid;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadAsync();
    }

    private Task LoadAsync() => RunAsync(async () =>
    {
        try
        {
            await App.Sync.FlushAsync();
            var data = await App.Sync.GetAsync<Paged<RequestDto>>("requests", "requests?openOnly=true&size=200");
            await App.Sync.GetAsync<Paged<EquipmentDto>>("equipment", "equipment?size=500");   // чтобы сканер работал без сети
            _list.ItemsSource = data?.Items.ConvertAll(r => new Row(r));

            var queue = App.Sync.Queue;
            _state.Text = (App.Sync.IsOnline ? "На связи" : "Нет связи, данные из памяти") + (queue.Count > 0 ? $" · черновиков: {queue.Count}" : "");
            foreach (var failed in queue.Where(q => q.Error is not null))
            {
                await DisplayAlert(failed.Title, $"Сервер не принял: {failed.Error}", "Убрать");
                App.Sync.Discard(failed.Id);
            }
        }
        finally { _refresh.IsRefreshing = false; }
    });
}
