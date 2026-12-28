using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Toir.Client;
using Toir.Contracts;
using Toir.Desktop.Services;

namespace Toir.Desktop.ViewModels;

/// <summary>Строка таблицы: DTO плюс русские подписи.</summary>
public record RequestRow(RequestDto R)
{
    public string Type => Labels.Of(R.Type);
    public string Priority => Labels.Of(R.Priority);
    public string Status => Labels.Of(R.Status);
    public string Created => R.CreatedAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string Brigade => R.BrigadeNumber is { } n ? $"№{n}" : "–";
}

public record EquipmentRow(EquipmentDto E)
{
    public string Status => Labels.Of(E.Status);
    public string Commissioned => E.CommissionedOn.ToString("dd.MM.yyyy");
    public override string ToString() => $"{E.InventoryNumber} {E.Name} {E.Model}";
}

public record ReportRow(ReportDto R)
{
    public string Type => Labels.Of(R.Type);
    public string Period => $"{R.From:dd.MM.yyyy} – {R.To:dd.MM.yyyy}";
    public string Status => Labels.Of(R.Status);
    public string Format => R.Format.ToUpper();
}

public record Option(string Code, string Text)
{
    public override string ToString() => Text;
}

public partial class MainViewModel : ObservableObject
{
    private readonly ApiClient _api;
    private readonly SyncService _sync;
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer = new();

    public MainViewModel(ApiClient api, SyncService sync, AppSettings settings)
    {
        (_api, _sync, _settings) = (api, sync, settings);
        ServerUrl = settings.ServerUrl;
        SyncMinutes = settings.SyncMinutes;
        ReportType = ReportTypes[0];
        ReportFormat = Formats[0];
        Priority = Priorities[0];
        _sync.Changed += () => Dispatcher.UIThread.Post(UpdateState);
        _api.SessionChanged += () => Dispatcher.UIThread.Post(UpdateState);
        _timer.Tick += async (_, _) => await SyncAsync();
        _ = _api.ListenAsync(e => Dispatcher.UIThread.Post(() => OnEvent(e)), CancellationToken.None);
        if (_sync.TryRestoreSession()) _ = StartAsync();
    }

    /// <summary>Уведомление ОС показывает окно: ему нужен дескриптор.</summary>
    public event Action<string, string>? NotificationRequested;

    // ----- вход -----
    [ObservableProperty] public partial string Email { get; set; } = "";
    [ObservableProperty] public partial string Password { get; set; } = "";
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool IsLoggedIn { get; set; }
    [ObservableProperty] public partial string UserName { get; set; } = "";

    [RelayCommand]
    private Task LoginAsync() => RunAsync(async () =>
    {
        SaveSettings();
        await _api.LoginAsync(Email.Trim(), Password);
        Password = "";
        await StartAsync();
    });

    [RelayCommand]
    private async Task LogoutAsync()
    {
        _timer.Stop();
        await _api.LogoutAsync();
        IsLoggedIn = false;
        Requests.Clear();
        Equipment.Clear();
        Reports.Clear();
    }

    private async Task StartAsync()
    {
        IsLoggedIn = true;
        UserName = _api.User!.FullName;
        OnPropertyChanged(nameof(CanReport));
        OnPropertyChanged(nameof(CanImport));
        OnPropertyChanged(nameof(CanCreate));
        _timer.Interval = TimeSpan.FromMinutes(SyncMinutes);
        _timer.Start();
        await SyncAsync();
    }

    // ----- состояние связи и синхронизация -----
    [ObservableProperty] public partial string State { get; set; } = "";
    public ObservableCollection<PendingAction> Pending { get; } = [];
    [ObservableProperty] public partial bool HasPending { get; set; }

    [RelayCommand]
    public Task SyncAsync() => RunAsync(async () =>
    {
        if (!IsLoggedIn) return;
        var sent = await _sync.FlushAsync();
        Fill(Equipment, (await _sync.GetAsync<Paged<EquipmentDto>>("equipment", "equipment?size=500"))?.Items.Select(e => new EquipmentRow(e)));
        Fill(Materials, await _sync.GetAsync<List<Material>>("materials", "materials"));
        await LoadRequestsAsync();
        if (CanReport) await LoadReportsAsync();
        UpdateState();
        if (sent > 0) Message = $"Отправлено операций из офлайна: {sent}";
    });

    [RelayCommand]
    private void Discard(PendingAction a) => _sync.Discard(a.Id);

    private void UpdateState()
    {
        if (_api.User is null) { IsLoggedIn = false; return; }
        Fill(Pending, _sync.Queue);
        HasPending = Pending.Count > 0;
        State = (_sync.IsOnline ? $"На связи · обновлено {DateTime.Now:HH:mm}" : "Нет связи · показаны сохранённые данные")
            + (HasPending ? $" · ждут отправки: {Pending.Count}" : "");
    }

    private DateTime _lastReload;

    private async void OnEvent(ToirEvent e)
    {
        if (!IsLoggedIn) return;
        if (e.Type != ToirEvent.DataChanged) NotificationRequested?.Invoke(e.Title, e.Text);
        // события приходят пачками, списки перечитываем не чаще раза в 2 секунды
        if (DateTime.Now - _lastReload < TimeSpan.FromSeconds(2)) return;
        _lastReload = DateTime.Now;
        await Task.Delay(2000);
        await SyncAsync();
    }

    // ----- заявки -----
    public ObservableCollection<RequestRow> Requests { get; } = [];
    public ObservableCollection<Material> Materials { get; } = [];
    [ObservableProperty] public partial bool OpenOnly { get; set; } = true;
    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(CanStart), nameof(CanWork), nameof(CanWriteOff), nameof(CanClose), nameof(HasRequest))]
    public partial RequestRow? Request { get; set; }

    [ObservableProperty] public partial string Report { get; set; } = "";
    [ObservableProperty] public partial Material? Material { get; set; }
    [ObservableProperty] public partial decimal? Quantity { get; set; } = 1;
    [ObservableProperty] public partial string WriteoffComment { get; set; } = "";

    private string Role => _api.User?.Role ?? "";
    private string? Status => Request?.R.Status;
    private bool InWork => Status is RequestStatus.InProgress or RequestStatus.Waiting;
    public bool HasRequest => Request is not null;
    public bool CanStart => Role is Roles.Foreman or Roles.Worker && Status is RequestStatus.Assigned or RequestStatus.Waiting;
    public bool CanWork => Role == Roles.Foreman && Status == RequestStatus.InProgress;
    public bool CanWriteOff => Role is Roles.Foreman or Roles.Master && InWork;
    public bool CanClose => Role is Roles.Master or Roles.RmsHead or Roles.ChiefEngineer && Status == RequestStatus.Done;
    public bool CanReport => Role is Roles.Engineer or Roles.Master or Roles.RmsHead or Roles.ChiefEngineer;
    public bool CanImport => CanReport;
    public bool CanCreate => Role != Roles.Admin;

    partial void OnOpenOnlyChanged(bool value) => _ = RunAsync(LoadRequestsAsync);
    partial void OnSearchChanged(string value) => _ = RunAsync(LoadRequestsAsync);

    private async Task LoadRequestsAsync()
    {
        // загружается всё сразу и фильтруется на месте: так поиск работает и без связи
        var selected = Request?.R.Id;
        var search = Search;
        var data = await _sync.GetAsync<Paged<RequestDto>>("requests", "requests?size=500");
        if (search != Search) return;
        Fill(Requests, data?.Items
            .Where(r => !OpenOnly || r.Status is not (RequestStatus.Closed or RequestStatus.Cancelled))
            .Where(r => $"{r.Number} {r.InventoryNumber} {r.Equipment} {r.Description}".Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            .Select(r => new RequestRow(r)));
        Request = Requests.FirstOrDefault(r => r.R.Id == selected);
    }

    private Task SendAsync(string title, string path, object? body = null) => RunAsync(async () =>
    {
        var done = await _sync.PostAsync(title, path, body);
        Message = done ? "Готово" : "Нет связи: операция сохранена и будет отправлена позже";
        if (done) await SyncAsync();
        else UpdateState();
    });

    [RelayCommand]
    private Task StartWorkAsync() => SendAsync($"Начать {Request!.R.Number}", $"requests/{Request.R.Id}/start");

    [RelayCommand]
    private Task CloseRequestAsync() => SendAsync($"Закрыть {Request!.R.Number}", $"requests/{Request.R.Id}/close");

    [RelayCommand]
    private async Task CompleteAsync()
    {
        if (Report.Trim().Length < 5) { Message = "Заполните отчёт о выполненных работах"; return; }
        // время фиксируется сейчас, даже если отправка произойдёт позже
        await SendAsync($"Завершить {Request!.R.Number}", $"requests/{Request.R.Id}/complete", new CompleteInput(Report, DateTimeOffset.Now));
        Report = "";
    }

    [RelayCommand]
    private async Task WriteOffAsync()
    {
        if (Material is null || Quantity is not > 0 || WriteoffComment.Trim().Length < 2) { Message = "Укажите материал, количество и комментарий"; return; }
        await SendAsync($"Списать {Material.Name}, {Quantity:0.##} {Material.Unit}", $"requests/{Request!.R.Id}/writeoffs",
            new WriteoffInput(Material.Id, Quantity.Value, WriteoffComment, Guid.NewGuid()));
        WriteoffComment = "";
    }

    // ----- новая аварийная заявка -----
    public Option[] Priorities { get; } = [new("high", "Высокий"), new("medium", "Средний"), new("low", "Низкий")];
    [ObservableProperty] public partial string Scan { get; set; } = "";
    [ObservableProperty] public partial EquipmentRow? NewEquipment { get; set; }
    [ObservableProperty] public partial string NewDescription { get; set; } = "";
    [ObservableProperty] public partial Option Priority { get; set; }
    [ObservableProperty] public partial int Tab { get; set; }

    /// <summary>Сканер штрих-кода работает как клавиатура: вводит номер и нажимает Enter.</summary>
    [RelayCommand]
    private void FindScanned()
    {
        var code = Scan.Trim();
        Scan = "";
        var found = Equipment.FirstOrDefault(e => e.E.InventoryNumber.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (found is null) { Message = $"Оборудование «{code}» не найдено"; return; }
        Message = "";
        NewEquipment = found;
        Tab = 1;
    }

    [RelayCommand]
    private async Task CreateRequestAsync()
    {
        if (NewEquipment is null || NewDescription.Trim().Length < 5) { Message = "Выберите оборудование и опишите неисправность"; return; }
        await SendAsync($"Заявка на {NewEquipment.E.InventoryNumber}", "requests",
            new RequestInput(NewEquipment.E.Id, "emergency", "TP", Priority.Code, NewDescription, null, null, ClientId: Guid.NewGuid()));
        (NewEquipment, NewDescription, Tab) = (null, "", 0);
    }

    // ----- оборудование -----
    public ObservableCollection<EquipmentRow> Equipment { get; } = [];

    public Task ExportAsync(string path) => RunAsync(async () =>
    {
        await Task.Run(() => EquipmentFile.Export(path, Equipment.Select(e => e.E).ToList()));
        Message = $"Сохранено: {path}";
    });

    public Task ImportAsync(string path) => RunAsync(async () =>
    {
        var items = await Task.Run(() => EquipmentFile.Import(path));
        var r = await _api.PostAsync<ImportResult>("equipment/import", items);
        await SyncAsync();
        Message = $"Импорт завершён: добавлено {r.Created}, обновлено {r.Updated}";
    });

    // ----- отчёты -----
    public ObservableCollection<ReportRow> Reports { get; } = [];
    public Option[] ReportTypes { get; } = [new("downtime", "Простои"), new("requests", "Заявки"), new("materials", "Расход материалов")];
    public Option[] Formats { get; } = [new("pdf", "PDF"), new("xlsx", "XLSX")];
    [ObservableProperty] public partial Option ReportType { get; set; }
    [ObservableProperty] public partial Option ReportFormat { get; set; }
    [ObservableProperty] public partial DateTime? From { get; set; } = DateTime.Today.AddMonths(-3);
    [ObservableProperty] public partial DateTime? To { get; set; } = DateTime.Today;
    [ObservableProperty, NotifyPropertyChangedFor(nameof(ReportReady), nameof(ReportPrintable))]
    public partial ReportRow? SelectedReport { get; set; }
    public bool ReportReady => SelectedReport?.R.Status == "ready";
    public bool ReportPrintable => ReportReady && SelectedReport!.R.Format == "pdf";
    public string ReportFileName => $"{SelectedReport!.R.Type}_{SelectedReport.R.From:yyyyMMdd}_{SelectedReport.R.To:yyyyMMdd}.{SelectedReport.R.Format}";

    private async Task LoadReportsAsync()
    {
        var selected = SelectedReport?.R.Id;
        Fill(Reports, (await _sync.GetAsync<List<ReportDto>>("reports", "reports"))?.Select(r => new ReportRow(r)));
        SelectedReport = Reports.FirstOrDefault(r => r.R.Id == selected);
    }

    [RelayCommand]
    private Task CreateReportAsync() => RunAsync(async () =>
    {
        if (From is null || To is null) { Message = "Укажите период"; return; }
        await _api.PostAsync<ReportDto>("reports", new ReportInput(ReportType.Code, DateOnly.FromDateTime(From.Value),
            DateOnly.FromDateTime(To.Value), null, ReportFormat.Code));
        Message = "Отчёт формируется, о готовности придёт уведомление";
        await LoadReportsAsync();
    });

    public Task DownloadReportAsync(string path) => RunAsync(async () =>
    {
        await File.WriteAllBytesAsync(path, await _api.DownloadAsync($"reports/{SelectedReport!.R.Id}/file"));
        WindowsShell.Open(path);
    });

    [RelayCommand]
    private Task PrintReportAsync() => RunAsync(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), ReportFileName);
        await File.WriteAllBytesAsync(path, await _api.DownloadAsync($"reports/{SelectedReport!.R.Id}/file"));
        WindowsShell.Print(path);
        Message = "Отчёт отправлен на печать";
    });

    // ----- настройки -----
    [ObservableProperty] public partial string ServerUrl { get; set; }
    [ObservableProperty] public partial int SyncMinutes { get; set; }
    public bool AutoStart
    {
        get => AppSettings.AutoStart;
        set { AppSettings.AutoStart = value; OnPropertyChanged(); }
    }

    [RelayCommand]
    private void SaveSettings()
    {
        if (!Uri.TryCreate(ServerUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) { Message = "Неверный адрес сервера"; return; }
        (_settings.ServerUrl, _settings.SyncMinutes) = (ServerUrl, Math.Max(SyncMinutes, 1));
        _settings.Save();
        _api.BaseUrl = ServerUrl;
        _timer.Interval = TimeSpan.FromMinutes(_settings.SyncMinutes);
        Message = "Настройки сохранены";
    }

    // ----- вспомогательное -----
    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            Message = "";
            await action();
        }
        catch (ApiException e) { Message = e.Message; }
        catch (Exception e) when (ApiClient.IsOffline(e)) { Message = e is IOException ? e.Message : "Нет связи с сервером"; }
        catch (Exception e) when (e is FormatException or UnauthorizedAccessException) { Message = e.Message; }
    }

    private static void Fill<T>(ObservableCollection<T> target, IEnumerable<T>? items)
    {
        var list = items?.ToList() ?? [];
        target.Clear();
        list.ForEach(target.Add);
    }
}
