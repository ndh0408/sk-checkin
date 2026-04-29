namespace SKCheckin.Application.Common;

public static class TimeZoneHelper
{
    private static readonly Lazy<TimeZoneInfo> VnTimeZoneLazy = new(() =>
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Ho_Chi_Minh"); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
    });

    public static TimeZoneInfo VietnamTimeZone => VnTimeZoneLazy.Value;

    public static DateTime ToVietnamTime(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), VietnamTimeZone);

    public static DateTime ToUtc(DateTime localTime) =>
        TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(localTime, DateTimeKind.Unspecified), VietnamTimeZone);

    public static DateTime? ToUtcNullable(DateTime? localTime) =>
        localTime.HasValue ? ToUtc(localTime.Value) : null;
}
