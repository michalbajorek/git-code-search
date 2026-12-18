using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GitCodeSearch.Utilities;

/// <summary>
/// Shows an element by fading it in, and hides it by fading it out before it is collapsed, in place of a binding of
/// <see cref="UIElement.Visibility"/> which changes at once. The element starts collapsed, so set its Visibility to
/// Collapsed in XAML, as IsShown is false until its binding says otherwise. E.g. the work in progress in the status bar.
/// </summary>
internal static class FadeVisibility
{
    public static readonly DependencyProperty IsShownProperty = DependencyProperty.RegisterAttached(
        "IsShown", typeof(bool), typeof(FadeVisibility), new PropertyMetadata(false, OnIsShownChanged));

    public static bool GetIsShown(DependencyObject element) => (bool)element.GetValue(IsShownProperty);

    public static void SetIsShown(DependencyObject element, bool value) => element.SetValue(IsShownProperty, value);

    /// <summary>
    /// How far below its place the element starts when it comes in, rising into place as it fades in, e.g. a message
    /// of an empty list. Zero, the default, fades it in place.
    /// </summary>
    public static readonly DependencyProperty RiseProperty = DependencyProperty.RegisterAttached(
        "Rise", typeof(double), typeof(FadeVisibility), new PropertyMetadata(0.0));

    public static double GetRise(DependencyObject element) => (double)element.GetValue(RiseProperty);

    public static void SetRise(DependencyObject element, double value) => element.SetValue(RiseProperty, value);

    private static void OnIsShownChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        if ((bool)e.NewValue)
        {
            // a fade out under way turns back from where it is; a collapsed element starts from clear
            var fadeIn = new DoubleAnimation(1, Motion.Fast);
            bool comesIn = element.Visibility != Visibility.Visible;
            if (comesIn)
                fadeIn.From = 0;

            element.Visibility = Visibility.Visible;
            element.BeginAnimation(UIElement.OpacityProperty, fadeIn);

            double rise = GetRise(element);
            if (comesIn && rise != 0)
            {
                if (element.RenderTransform is not TranslateTransform translate || translate.IsFrozen)
                    element.RenderTransform = translate = new TranslateTransform();
                translate.BeginAnimation(TranslateTransform.YProperty,
                    new DoubleAnimation(rise, 0, Motion.Normal) { EasingFunction = Motion.Ease });
            }
        }
        else
        {
            var fadeOut = new DoubleAnimation(0, Motion.Normal);
            fadeOut.Completed += (_, _) =>
            {
                // shown again before the end of the fade
                if (!GetIsShown(element))
                    element.Visibility = Visibility.Collapsed;
            };
            element.BeginAnimation(UIElement.OpacityProperty, fadeOut);
        }
    }
}
