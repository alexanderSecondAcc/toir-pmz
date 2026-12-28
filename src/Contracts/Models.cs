using System.ComponentModel.DataAnnotations;

namespace Toir.Contracts;

public record Paged<T>(List<T> Items, int Total);

// ===== Аутентификация =====
public record LoginInput([Required, EmailAddress] string Email, [Required] string Password);

public record RegisterInput(
    [Required, EmailAddress] string Email,
    [Required, RegularExpression(PasswordRule.Pattern, ErrorMessage = PasswordRule.Message)] string Password,
    [Required, StringLength(100, MinimumLength = 3)] string FullName);

public record RefreshInput(string? RefreshToken);

public record ChangePasswordInput(
    [Required] string OldPassword,
    [Required, RegularExpression(PasswordRule.Pattern, ErrorMessage = PasswordRule.Message)] string NewPassword);

public static class PasswordRule
{
    public const string Pattern = @"^(?=.*[a-zа-яё])(?=.*[A-ZА-ЯЁ])(?=.*\d).{8,72}$";
    public const string Message = "Пароль: не менее 8 символов, строчная и прописная буквы, цифра";
}

public record UserDto(int Id, string Email, string FullName, string Role, int? WorkshopId, int? BrigadeId, bool IsActive);

/// <param name="RefreshToken">Веб-клиенту не возвращается: он получает его в HttpOnly cookie.</param>
public record TokenDto(string AccessToken, string? RefreshToken, UserDto User);

public record UserInput(
    [Required, EmailAddress] string Email,
    [Required, StringLength(100, MinimumLength = 3)] string FullName,
    [Required, AllowedValues("admin", "chief_engineer", "rms_head", "engineer", "master", "foreman", "worker")] string Role,
    int? WorkshopId, int? BrigadeId, bool IsActive,
    [RegularExpression(PasswordRule.Pattern, ErrorMessage = PasswordRule.Message)] string? Password);

// ===== Справочники (простые сущности, они же строки таблиц) =====
public interface IEntity { int Id { get; set; } }

public class Workshop : IEntity
{
    public int Id { get; set; }
    [Range(1, 999)] public int Number { get; set; }
    [Required, StringLength(200)] public string Name { get; set; } = "";
    [Required, StringLength(20)] public string ShortName { get; set; } = "";
    public string? Purpose { get; set; }
    public string? Chief { get; set; }
    public string? Master { get; set; }
}

public class Brigade : IEntity
{
    public int Id { get; set; }
    [Range(1, 999)] public int Number { get; set; }
    [Required, StringLength(200)] public string Specialization { get; set; } = "";
    [Range(1, 200)] public int Headcount { get; set; }
    [Range(1, int.MaxValue)] public int WorkshopId { get; set; }
}

public class MaintenanceType
{
    [Required, RegularExpression(@"^[A-Z]{2}(-\d)?$")] public string Code { get; set; } = "";
    [Required, StringLength(200)] public string Name { get; set; } = "";
    [Range(1, 3650)] public int? PeriodDays { get; set; }
    public string? Description { get; set; }
}

public class MaintenanceNorm : IEntity
{
    public int Id { get; set; }
    [Required, StringLength(100)] public string Model { get; set; } = "";
    [Required] public string TypeCode { get; set; } = "";
    [Range(0.1, 10000)] public decimal HoursMin { get; set; }
    [Range(0.1, 10000)] public decimal HoursMax { get; set; }
}

public class Material : IEntity
{
    public int Id { get; set; }
    [Required, StringLength(20)] public string Code { get; set; } = "";
    [Required, StringLength(200)] public string Name { get; set; } = "";
    [Required, StringLength(10)] public string Unit { get; set; } = "";
    [Range(0, 9999999)] public decimal Stock { get; set; }
    [Range(0, 9999999)] public decimal MinStock { get; set; }
    public string? Location { get; set; }
}

// ===== Оборудование =====
public record EquipmentDto(int Id, string InventoryNumber, string Name, string Model, DateOnly CommissionedOn,
    string Status, int WorkshopId, string Workshop, bool IsCritical);

public record EquipmentInput(
    [Required, RegularExpression(@"^[A-Za-zА-Яа-я0-9\-]{2,30}$", ErrorMessage = "Инвентарный номер: буквы, цифры и дефис")] string InventoryNumber,
    [Required, StringLength(200)] string Name,
    [Required, StringLength(100)] string Model,
    DateOnly CommissionedOn,
    [Required, AllowedValues("active", "repair", "idle", "decommissioned")] string Status,
    [Range(1, int.MaxValue)] int WorkshopId,
    bool IsCritical);

public record ImportResult(int Created, int Updated);

// ===== Заявки =====
public record RequestDto(int Id, string Number, int EquipmentId, string InventoryNumber, string Equipment,
    int WorkshopId, string Workshop, string Type, string TypeCode, string Priority, string Status,
    string Description, string? Cause, int? BrigadeId, int? BrigadeNumber, string? Report,
    double? Latitude, double? Longitude, string CreatedBy, DateTime CreatedAt,
    DateTime? StartedAt, DateTime? CompletedAt, DateTime? ClosedAt);

public record RequestDetailsDto(RequestDto Request, decimal? NormHoursMin, decimal? NormHoursMax,
    List<HistoryDto> History, List<WriteoffDto> Writeoffs, List<int> PhotoIds);

public record HistoryDto(string? OldStatus, string NewStatus, string ChangedBy, DateTime ChangedAt);

public record WriteoffDto(int Id, int MaterialId, string Material, string Unit, decimal Quantity,
    string Comment, string CreatedBy, DateTime CreatedAt);

/// <param name="ClientId">Генерирует клиент; повторная отправка не создаст вторую заявку.</param>
public record RequestInput(
    [Range(1, int.MaxValue)] int EquipmentId,
    [Required, AllowedValues("emergency", "planned")] string Type,
    string? TypeCode,
    [Required, AllowedValues("low", "medium", "high")] string Priority,
    [Required, StringLength(2000, MinimumLength = 5)] string Description,
    [StringLength(1000)] string? Cause,
    int? BrigadeId,
    [Range(-90.0, 90.0)] double? Latitude = null,
    [Range(-180.0, 180.0)] double? Longitude = null,
    Guid? ClientId = null);

public record RequestEditInput(
    [Required, AllowedValues("low", "medium", "high")] string Priority,
    [Required, StringLength(2000, MinimumLength = 5)] string Description,
    [StringLength(1000)] string? Cause);

public record AssignInput([Range(1, int.MaxValue)] int BrigadeId);

public record CompleteInput([Required, StringLength(4000, MinimumLength = 5)] string Report, DateTimeOffset? CompletedAt);

public record WriteoffInput(
    [Range(1, int.MaxValue)] int MaterialId,
    [Range(0.01, 1000000)] decimal Quantity,
    [Required, StringLength(500, MinimumLength = 2)] string Comment,
    Guid? ClientId = null);

public record WriteoffResult(int WriteoffId, decimal StockLeft, bool IsLow);

public record CloseResult(DateOnly? NextMaintenance);

// ===== График ТО =====
/// <param name="BrigadeLoad">Сколько незавершённых заявок сейчас у бригады.</param>
public record ScheduleDto(int Id, int EquipmentId, string InventoryNumber, string Equipment, int WorkshopId,
    string TypeCode, DateOnly PlannedDate, int? BrigadeId, int? BrigadeNumber, string Status, int BrigadeLoad);

public record ScheduleInput([Range(1, int.MaxValue)] int EquipmentId, [Required] string TypeCode,
    DateOnly PlannedDate, int? BrigadeId);

// ===== Дашборд, отчёты, уведомления =====
public record ChartItem(string Label, decimal Value);

public record DashboardDto(int OpenRequests, int EmergencyRequests, int EquipmentActive, int EquipmentTotal,
    decimal DowntimeHours30, int LowMaterials, List<ChartItem> RequestsByStatus,
    List<ChartItem> DowntimeByWorkshop, List<ChartItem> DowntimeByReason, List<ScheduleDto> Upcoming);

public record ReportInput(
    [Required, AllowedValues("downtime", "requests", "materials")] string Type,
    DateOnly From, DateOnly To, int? WorkshopId,
    [Required, AllowedValues("pdf", "xlsx")] string Format);

public record ReportDto(int Id, string Type, string Format, DateOnly From, DateOnly To, int? WorkshopId,
    string Status, DateTime CreatedAt, DateTime? CompletedAt);

public record ReportChart(string Title, string Unit, List<ChartItem> Items);

public record ReportData(string Title, string Period, string Workshop, List<ChartItem> Totals,
    List<ReportChart> Charts, List<string> Columns, List<List<object?>> Rows);

public record NotificationDto(int Id, string Type, string Title, string Text, int? EntityId, DateTime CreatedAt, bool IsRead);

public record AuditDto(long Id, DateTime At, string Service, string? UserName, string Method, string Path, int Status, string? Ip);

/// <summary>Событие в брокере. Кому оно видно, определяют UserId, WorkshopId и BrigadeId.</summary>
public record ToirEvent(string Type, string Title, string Text, int? EntityId = null,
    int? WorkshopId = null, int? BrigadeId = null, int? UserId = null)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    /// <summary>Служебное событие «данные изменились»: не сохраняется и не показывается.</summary>
    public const string DataChanged = "data.changed";
}
