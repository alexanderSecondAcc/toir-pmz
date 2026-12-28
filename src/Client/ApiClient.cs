using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Toir.Contracts;

namespace Toir.Client;

/// <summary>Сервер ответил ошибкой. Отсутствие связи сюда не относится.</summary>
public class ApiException(string message, HttpStatusCode status) : Exception(message)
{
    public HttpStatusCode Status { get; } = status;
}

/// <summary>HTTP-клиент API: вход, автоматическое обновление токена, поток событий.</summary>
public class ApiClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private string? _access;

    public string BaseUrl { get; set; } = "http://localhost:3000";
    public UserDto? User { get; private set; }
    public string? RefreshToken { get; private set; }

    /// <summary>Токены сменились: их нужно сохранить (или удалить, если пользователь вышел).</summary>
    public event Action? SessionChanged;

    public async Task LoginAsync(string email, string password) =>
        SetSession(await SendAsync<TokenDto>(HttpMethod.Post, "auth/login", new LoginInput(email, password), auth: false));

    /// <summary>Продолжить сохранённую сессию. Без связи работает с данными из кэша.</summary>
    public void Restore(UserDto user, string refreshToken) => (User, RefreshToken) = (user, refreshToken);

    public async Task LogoutAsync()
    {
        try { await SendAsync(HttpMethod.Post, "auth/logout", new RefreshInput(RefreshToken), auth: false); }
        catch (Exception e) when (IsOffline(e) || e is ApiException) { /* локально выходим в любом случае */ }
        SetSession(null);
    }

    public Task<T> GetAsync<T>(string path) => SendAsync<T>(HttpMethod.Get, path);
    public Task<T> PostAsync<T>(string path, object? body = null) => SendAsync<T>(HttpMethod.Post, path, body);

    public async Task<T> SendAsync<T>(HttpMethod method, string path, object? body = null, bool auth = true)
    {
        using var r = await SendAsync(method, path, body, auth);
        return (await r.Content.ReadFromJsonAsync<T>(Json))!;
    }

    public async Task<byte[]> DownloadAsync(string path)
    {
        using var r = await SendAsync(HttpMethod.Get, path);
        return await r.Content.ReadAsByteArrayAsync();
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, bool auth = true) =>
        SendCoreAsync(() => new HttpRequestMessage(method, Url(path))
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json)
        }, auth);

    public async Task UploadPhotoAsync(int requestId, byte[] photo)
    {
        using var _ = await SendCoreAsync(() =>
        {
            var file = new ByteArrayContent(photo);
            file.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
            return new HttpRequestMessage(HttpMethod.Post, Url($"requests/{requestId}/photos"))
            {
                Content = new MultipartFormDataContent { { file, "file", "photo.jpg" } }
            };
        }, true);
    }

    /// <summary>Слушает SSE и переподключается, пока не отменят.</summary>
    public async Task ListenAsync(Action<ToirEvent> handler, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (User is not null)
                {
                    using var r = await SendCoreAsync(() => new HttpRequestMessage(HttpMethod.Get, Url("notifications/stream")), true, ct);
                    using var reader = new StreamReader(await r.Content.ReadAsStreamAsync(ct));
                    while (await reader.ReadLineAsync(ct) is { } line)
                        if (line.StartsWith("data: ")) handler(JsonSerializer.Deserialize<ToirEvent>(line.AsSpan(6), Json)!);
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { /* нет связи, попробуем позже */ }
            await Task.Delay(TimeSpan.FromSeconds(5), ct).ContinueWith(_ => { }, CancellationToken.None);
        }
    }

    public static bool IsOffline(Exception e) =>
        e is HttpRequestException or IOException or OperationCanceledException
        || e is ApiException { Status: HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout };

    private string Url(string path) => $"{BaseUrl.TrimEnd('/')}/api/{path}";

    private async Task<HttpResponseMessage> SendCoreAsync(Func<HttpRequestMessage> create, bool auth, CancellationToken ct = default)
    {
        if (auth && _access is null) await RefreshAsync(null);
        var used = _access;
        var r = await SendOnceAsync(create(), auth, ct);
        if (auth && r.StatusCode == HttpStatusCode.Unauthorized)
        {
            r.Dispose();
            await RefreshAsync(used);
            r = await SendOnceAsync(create(), auth, ct);
        }
        if (r.IsSuccessStatusCode) return r;
        using (r) throw new ApiException(await ErrorTextAsync(r), r.StatusCode);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpRequestMessage message, bool auth, CancellationToken ct)
    {
        if (auth && _access is not null) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
        // срок на получение заголовков; поток событий после этого живёт сколько нужно
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        return await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
    }

    private async Task RefreshAsync(string? expired)
    {
        await _refreshLock.WaitAsync();
        try
        {
            if (_access != expired) return;   // уже обновил параллельный запрос
            try
            {
                SetSession(await SendAsync<TokenDto>(HttpMethod.Post, "auth/refresh", new RefreshInput(RefreshToken), auth: false));
            }
            catch (ApiException e) when (e.Status == HttpStatusCode.Unauthorized)
            {
                SetSession(null);
                throw;
            }
        }
        finally { _refreshLock.Release(); }
    }

    private void SetSession(TokenDto? t)
    {
        (_access, RefreshToken, User) = (t?.AccessToken, t?.RefreshToken, t?.User);
        SessionChanged?.Invoke();
    }

    private static async Task<string> ErrorTextAsync(HttpResponseMessage r)
    {
        try
        {
            using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            if (doc.RootElement.TryGetProperty("errors", out var errors))
                return string.Join(". ", errors.EnumerateObject().SelectMany(p => p.Value.EnumerateArray()).Select(v => v.GetString()));
            if (doc.RootElement.TryGetProperty("title", out var title) && title.GetString() is { } t && t.Any(c => c is >= 'А' and <= 'я')) return t;
        }
        catch (JsonException) { /* ответ не от нашего API */ }
        return r.StatusCode switch
        {
            HttpStatusCode.Forbidden => "Недостаточно прав",
            HttpStatusCode.NotFound => "Не найдено",
            HttpStatusCode.TooManyRequests => "Слишком много запросов, подождите минуту",
            _ => $"Ошибка сервера ({(int)r.StatusCode})"
        };
    }
}
