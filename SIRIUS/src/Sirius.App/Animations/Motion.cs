using System;
using System.Windows;
using System.Windows.Media.Animation;

namespace Sirius.App.Animations;

/// <summary>
/// Durées et courbes d'accélération partagées par l'interface.
/// Toutes les animations sont non bloquantes : elles n'attendent jamais
/// la fin d'un transfert et n'interviennent pas dans le moteur BitTorrent.
/// </summary>
public static class Motion
{
    public static readonly Duration Quick = TimeSpan.FromSeconds(0.18);
    public static readonly Duration Medium = TimeSpan.FromSeconds(0.32);
    public static readonly Duration Slow = TimeSpan.FromSeconds(0.55);
    public static readonly Duration LogoEntrance = TimeSpan.FromSeconds(1.9);

    public static IEasingFunction EaseOut => new CubicEase { EasingMode = EasingMode.EaseOut };
    public static IEasingFunction EaseOutStrong => new QuarticEase { EasingMode = EasingMode.EaseOut };
    public static IEasingFunction EaseOutQuint => new QuinticEase { EasingMode = EasingMode.EaseOut };
    public static IEasingFunction EaseInOut => new SineEase { EasingMode = EasingMode.EaseInOut };

    public static DoubleAnimation Fade(double from, double to, Duration duration, TimeSpan? beginTime = null, IEasingFunction? easing = null)
    {
        var animation = new DoubleAnimation(from, to, duration)
        {
            EasingFunction = easing ?? EaseOut,
            FillBehavior = FillBehavior.HoldEnd
        };

        if (beginTime is not null)
            animation.BeginTime = beginTime;

        return animation;
    }

    public static DoubleAnimation Slide(double from, double to, Duration duration, IEasingFunction? easing = null)
        => new(from, to, duration)
        {
            EasingFunction = easing ?? EaseOutQuint,
            FillBehavior = FillBehavior.HoldEnd
        };
}