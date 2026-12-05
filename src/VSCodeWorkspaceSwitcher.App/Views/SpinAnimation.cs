using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VSCodeWorkspaceSwitcher.App;

/// <summary>
/// Attached property that lets an element rotate continuously while it is true (the fetch symbol while git runs).
/// Used instead of a named Storyboard in style trigger Enter/ExitActions: StopStoryboard looks the storyboard up by
/// name in the style's name scope, and a style derived via BasedOn does not have that name – stopping then throws
/// and leaves the element animating. Starting and removing the animation directly needs no name at all.
/// </summary>
public static class SpinAnimation
{
    /// <summary>Whether the element rotates; settable from style triggers.</summary>
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(SpinAnimation), new PropertyMetadata(false, OnIsActiveChanged));

    /// <summary>Reads <see cref="IsActiveProperty"/>.</summary>
    public static bool GetIsActive(DependencyObject element) => (bool)element.GetValue(IsActiveProperty);

    /// <summary>Writes <see cref="IsActiveProperty"/>.</summary>
    public static void SetIsActive(DependencyObject element, bool value) => element.SetValue(IsActiveProperty, value);

    private static void OnIsActiveChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not UIElement target)
        {
            return;
        }

        // Own transform per element – a shared (e.g. style-set) transform would be frozen and not animatable.
        if (target.RenderTransform is not RotateTransform rotation || rotation.IsFrozen)
        {
            rotation = new RotateTransform();
            target.RenderTransform = rotation;
            target.RenderTransformOrigin = new Point(0.5, 0.5);
        }

        if ((bool)e.NewValue)
        {
            rotation.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            });
        }
        else
        {
            // null removes the animation; back to upright so the idle symbol never stays tilted.
            rotation.BeginAnimation(RotateTransform.AngleProperty, null);
            rotation.Angle = 0;
        }
    }
}
