using System.Text.Json;
using Toir.Contracts;

namespace Toir.Client;

/// <summary>Операция, ожидающая связи.</summary>
public class PendingAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Title { get; set; } = "";
    public string Path { get; set; } = "";
    public JsonElement? Body { get; set; }
    public byte[]? Photo { get; set; }        // прикрепляется к созданной заявке
    public int? CreatedRequestId { get; set; } // заявка уже создана, осталось отправить фото
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public string? Error { get; set; }        // сервер отклонил, нужно решение пользователя
}

/// <summary>Офлайн-режим: кэш для чтения и очередь изменений.</summary>
public class SyncService
{
    private const string Session = "session";
    private record SavedSession(UserDto User, string RefreshToken);

    private readonly ApiClient _api;
    private readonly LocalStore _store;
    private readonly SemaphoreSlim _flushLock = new(1, 1);
    private readonly Lock _queueLock = new();

    public SyncService(ApiClient api, LocalStore store)
    {
        (_api, _store) = (api, store);
        api.SessionChanged += () =>
        {
            if (api is { User: { } user, RefreshToken: { } token }) store.Save(Session, new SavedSession(user, token));
            else store.Delete(Session);
        };
    }

    public bool IsOnline { get; private set; } = true;
    public event Action? Changed;

    public bool TryRestoreSession()
    {
        if (_store.Load<SavedSession>(Session) is not { } s) return false;
        _api.Restore(s.User, s.RefreshToken);
        return true;
    }

    // у каждого пользователя свои файлы: чужая очередь не уйдёт от его имени
    private string Key(string name) => $"{_api.User?.Id}_{name}";

    public List<PendingAction> Queue
    {
        get { lock (_queueLock) return _store.Load<List<PendingAction>>(Key("queue")) ?? []; }
    }

    /// <summary>Свежие данные с сервера, а без связи последние сохранённые.</summary>
    public async Task<T?> GetAsync<T>(string name, string path)
    {
        try
        {
            var data = await _api.GetAsync<T>(path);
            _store.Save(Key(name), data);
            SetOnline(true);
            return data;
        }
        catch (Exception e) when (ApiClient.IsOffline(e))
        {
            SetOnline(false);
            return _store.Load<T>(Key(name));
        }
    }

    /// <summary>Выполняет POST сразу или ставит в очередь. true: сервер уже принял.</summary>
    public async Task<bool> PostAsync(string title, string path, object? body = null, byte[]? photo = null)
    {
        var action = new PendingAction
        {
            Title = title, Path = path, Photo = photo,
            Body = body is null ? null : JsonSerializer.SerializeToElement(body, body.GetType(), JsonSerializerOptions.Web)
        };
        try
        {
            await SendAsync(action);
            SetOnline(true);
            return true;
        }
        catch (Exception e) when (ApiClient.IsOffline(e))
        {
            EditQueue(q => q.Add(action));
            SetOnline(false);
            return false;
        }
    }

    /// <summary>Отправляет очередь по порядку. Возвращает число принятых операций.</summary>
    public async Task<int> FlushAsync()
    {
        if (_api.User is null || !await _flushLock.WaitAsync(0)) return 0;
        try
        {
            var sent = 0;
            foreach (var action in Queue.Where(a => a.Error is null))
            {
                try
                {
                    await SendAsync(action);
                    EditQueue(q => q.RemoveAll(a => a.Id == action.Id));
                    sent++;
                }
                catch (Exception e) when (ApiClient.IsOffline(e))
                {
                    EditQueue(q => Replace(q, action));
                    SetOnline(false);
                    return sent;
                }
                catch (ApiException e)
                {
                    action.Error = e.Message;
                    EditQueue(q => Replace(q, action));
                }
            }
            return sent;
        }
        finally { _flushLock.Release(); }
    }

    public void Discard(Guid id) => EditQueue(q => q.RemoveAll(a => a.Id == id));

    private async Task SendAsync(PendingAction a)
    {
        if (a.Photo is null)
        {
            using var _ = await _api.SendAsync(HttpMethod.Post, a.Path, a.Body);
            return;
        }
        a.CreatedRequestId ??= (await _api.PostAsync<RequestDto>(a.Path, a.Body)).Id;
        await _api.UploadPhotoAsync(a.CreatedRequestId.Value, a.Photo);
    }

    private static void Replace(List<PendingAction> q, PendingAction a)
    {
        var i = q.FindIndex(x => x.Id == a.Id);
        if (i >= 0) q[i] = a;
    }

    private void EditQueue(Action<List<PendingAction>> edit)
    {
        lock (_queueLock)
        {
            var q = Queue;
            edit(q);
            _store.Save(Key("queue"), q);
        }
        Changed?.Invoke();
    }

    private void SetOnline(bool value)
    {
        if (IsOnline == value) return;
        IsOnline = value;
        Changed?.Invoke();
    }
}
