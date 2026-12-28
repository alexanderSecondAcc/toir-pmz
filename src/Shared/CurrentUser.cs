using System.Security.Claims;
using Toir.Contracts;

namespace Toir.Shared;

public static class CurrentUser
{
    private static int? Int(ClaimsPrincipal u, string type) => int.TryParse(u.FindFirst(type)?.Value, out var v) ? v : null;

    public static int? Id(this ClaimsPrincipal u) => Int(u, "sub");
    public static string Name(this ClaimsPrincipal u) => u.Identity?.Name ?? "";
    // -1: роль привязана к цеху или бригаде, но привязка не задана, поэтому не видно ничего
    public static int WorkshopId(this ClaimsPrincipal u) => Int(u, "workshop") ?? -1;
    public static int BrigadeId(this ClaimsPrincipal u) => Int(u, "brigade") ?? -1;

    /// <summary>Мастер видит свой цех.</summary>
    public static bool IsMaster(this ClaimsPrincipal u) => u.IsInRole(Roles.Master);
    /// <summary>Бригадир и рабочий видят свою бригаду.</summary>
    public static bool IsBrigade(this ClaimsPrincipal u) => u.IsInRole(Roles.Foreman) || u.IsInRole(Roles.Worker);
}
