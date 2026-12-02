using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Sirius.App.Controls;

/// <summary>
/// Bouton hamburger dont les trois lignes se transforment en croix animée.
/// </summary>
public partial class HamburgerButton : UserControl
{
    public HamburgerButton()
    {
        InitializeComponent();
        Loaded += (_, _) => ApplyState(IsOpen, animate: false);
    }

    public static readonly DependencyProperty IsOpenProperty = DependencyProperty.Register(
        nameof(IsOpen), typeof(bool), typeof(HamburgerButton),
        new PropertyMetadata(false, (d, e) => ((HamburgerButton)d).ApplyState((bool)e.NewValue, animate: true)));

    public static readonly DependencyProperty ReducedMotionProperty = DependencyProperty.Register(
        nameof(ReducedMotion), typeof(bool), typeof(HamburgerButton), new PropertyMetadata(false));

    public bool IsOpen
    {
        get => (bool)GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    public bool ReducedMotion
    {
        get => (bool)GetValue(ReducedMotionProperty);
        set => SetValue(ReducedMotionProperty, value);
    }

    public event EventHandler? ToggleRequested;

    private void Host_Click(object sender, RoutedEventArgs e)
        => ToggleRequested?.Invoke(this, EventArgs.Empty);

    private void ApplyState(bool open, bool animate)
    {
        var duration = ReducedMotion || !animate ? TimeSpan.Zero : TimeSpan.FromSeconds(0.26);

        if (duration == TimeSpan.Zero)
        {
            Line1Rotate.Angle = open ? 45 : 0;
            Line3Rotate.Angle = open ? -45 : 0;
            Line1Shift.Y = open ? 6.1 : 0;
            Line3Shift.Y = open ? -6.1 : 0;
            Line2Scale.ScaleX = open ? 0 : 1;
            Line2.Opacity = open ? 0 : 1;
            return;
        }

        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        Animate(Line1Rotate, RotateTransform.AngleProperty, open ? 45 : 0, ease, duration);
        Animate(Line3Rotate, RotateTransform.AngleProperty, open ? -45 : 0, ease, duration);
        Animate(Line1Shift, System.Windows.Media.TranslateTransform.YProperty, open ? 6.1 : 0, ease, duration);
        Animate(Line3Shift, System.Windows.Media.TranslateTransform.YProperty, open ? -6.1 : 0, ease, duration);
        Animate(Line2Scale, System.Windows.Media.ScaleTransform.ScaleXProperty, open ? 0 : 1, ease, duration);

        var fade = new DoubleAnimation(open ? 0 : 1, duration) { EasingFunction = ease };
        Line2.BeginAnimation(OpacityProperty, fade);
    }

    private static void Animate(System.Windows.Media.Animation.Animatable target, DependencyProperty property, double to, IEasingFunction ease, TimeSpan duration)
    {
        var animation = new DoubleAnimation(to, duration)
        {
            EasingFunction = ease,
            FillBehavior = FillBehavior.HoldEnd
        };
        target.BeginAnimation(property, animation);
    }
}