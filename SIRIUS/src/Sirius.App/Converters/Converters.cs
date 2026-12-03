using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Sirius.Core.Models;

namespace Sirius.App.Converters;

/// <summary>Résout un chemin d'asset embarqué en image WPF.</summary>
public sealed class AssetUriConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            // Visuel hébergé (catalogue Supabase) : WPF le télécharge lui-même.
            if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                path.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var remote = new BitmapImage();
                remote.BeginInit();
                remote.UriSource = new Uri(path, UriKind.Absolute);
                remote.CacheOption = BitmapCacheOption.OnDemand;
                remote.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                remote.EndInit();
                return remote;
            }

            // Visuel déjà téléchargé par le catalogue (fichier local).
            if (Path.IsPathRooted(path) && File.Exists(path))
            {
                var local = new BitmapImage();
                local.BeginInit();
                local.UriSource = new Uri(path, UriKind.Absolute);
                local.CacheOption = BitmapCacheOption.OnLoad;
                local.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                local.EndInit();
                local.Freeze();
                return local;
            }

            var uri = path.StartsWith("pack://", StringComparison.OrdinalIgnoreCase)
                ? new Uri(path, UriKind.Absolute)
                : new Uri($"pack://application:,,,/{path.TrimStart('/', '\\')}", UriKind.Absolute);

            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = uri;
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b ? !b : false;
}

public sealed class BooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && b ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is Visibility v && v == Visibility.Visible;
}

public sealed class InverseBooleanToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is bool b && b ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class DownloadStateBrushConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var brushKey = value is DownloadState state
            ? state switch
            {
                DownloadState.Completed => "SuccessBrush",
                DownloadState.Error => "DangerBrush",
                DownloadState.Paused => "WarningBrush",
                DownloadState.Verifying => "#FF9FB4FF",
                _ => "TextPrimaryBrush"
            }
            : "TextPrimaryBrush";

        if (Application.Current.TryFindResource(brushKey) is Brush brush)
            return brush;

        return new SolidColorBrush(Colors.White);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class FileNameConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string path || string.IsNullOrWhiteSpace(path))
            return string.Empty;
        return Path.GetFileName(path);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
public sealed class MultiplyConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is double d && parameter is string text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var factor))
            return d * factor;
        return value ?? 0d;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
