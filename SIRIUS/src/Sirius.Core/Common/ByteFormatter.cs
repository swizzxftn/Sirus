using System.Globalization;

namespace Sirius.Core.Common;

public static class ByteFormatter
{
    private static readonly string[] Units = ["o", "Ko", "Mo", "Go", "To"];

    public static string Format(long bytes)
    {
        if (bytes < 0)
            return "—";

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0
            ? $"{value:0} {Units[unit]}"
            : $"{value.ToString(value >= 100 ? "0" : value >= 10 ? "0.0" : "0.00", CultureInfo.CurrentCulture)} {Units[unit]}";
    }

    public static string FormatSpeed(long bytesPerSecond)
        => bytesPerSecond <= 0 ? "0 o/s" : $"{Format(bytesPerSecond)}/s";

    public static string FormatEta(TimeSpan? eta)
    {
        if (eta is null || eta.Value <= TimeSpan.Zero || eta.Value == TimeSpan.MaxValue)
            return "—";

        var value = eta.Value;

        // Au-delà d'une semaine, l'estimation ne vaut plus rien : les vitesses
        // d'un torrent varient trop pour qu'elle soit honnête.
        if (value.TotalDays > 7)
            return "—";

        if (value.TotalDays >= 1)
            return $"{(int)value.TotalDays} j {value.Hours} h";
        if (value.TotalHours >= 1)
            return $"{(int)value.TotalHours} h {value.Minutes:00} min";
        if (value.TotalMinutes >= 1)
            return $"{(int)value.TotalMinutes} min {value.Seconds:00} s";
        return $"{Math.Max(0, value.Seconds)} s";
    }
}