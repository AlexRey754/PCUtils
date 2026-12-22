namespace PCUtils.App;

internal static class Format
{
    private const double Mebibyte = 1024 * 1024;
    private const double Gibibyte = Mebibyte * 1024;

    public static string Bytes(double bytes) =>
        bytes >= Gibibyte ? $"{bytes / Gibibyte:0.0}\u00A0ГБ" : $"{bytes / Mebibyte:0}\u00A0МБ";

    public static string Percent(double? value) => value is null ? "нет данных" : $"{value:0} %";

    public static string Temperature(double? value) => value is null ? "нет данных" : $"{value:0} °C";
}
