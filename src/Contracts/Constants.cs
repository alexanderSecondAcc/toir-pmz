namespace Toir.Contracts;

public static class Roles
{
    public const string Admin = "admin";
    public const string ChiefEngineer = "chief_engineer";
    public const string RmsHead = "rms_head";
    public const string Engineer = "engineer";
    public const string Master = "master";
    public const string Foreman = "foreman";
    public const string Worker = "worker";

    // Наборы ролей для [Authorize(Roles = ...)]
    public const string Managers = $"{ChiefEngineer},{RmsHead}";
    public const string Planners = $"{Managers},{Engineer}";
    public const string References = $"{Managers},{Admin}";
}

public static class RequestStatus
{
    public const string New = "new";
    public const string Assigned = "assigned";
    public const string InProgress = "in_progress";
    public const string Waiting = "waiting";
    public const string Done = "done";
    public const string Closed = "closed";
    public const string Cancelled = "cancelled";
}

/// <summary>Русские подписи кодов, общие для всех клиентов на C#.</summary>
public static class Labels
{
    private static readonly Dictionary<string, string> Map = new()
    {
        ["new"] = "Новая", ["assigned"] = "Назначена", ["in_progress"] = "В работе",
        ["waiting"] = "Ждёт материалы", ["done"] = "Выполнена", ["closed"] = "Закрыта", ["cancelled"] = "Отменена",
        ["emergency"] = "Аварийная", ["planned"] = "Плановая",
        ["low"] = "Низкий", ["medium"] = "Средний", ["high"] = "Высокий",
        ["active"] = "Активно", ["repair"] = "В ремонте", ["idle"] = "В простое", ["decommissioned"] = "Списано",
        ["downtime"] = "Простои", ["requests"] = "Заявки", ["materials"] = "Расход материалов",
        ["queued"] = "В очереди", ["processing"] = "Формируется", ["ready"] = "Готов", ["failed"] = "Ошибка"
    };

    public static string Of(string? code) => code is null ? "" : Map.GetValueOrDefault(code, code);
}
