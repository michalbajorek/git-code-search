using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The line of the accent under a focused text box grows from its middle, as the underline of the selected tab,
/// in place of the line of the Fluent theme which comes at once; <see cref="ThemeManager"/> takes that one away.
/// Also under the text of an editable combo box, which is a text box of its template.
/// </summary>
internal static class FocusUnderline
{
    private const string BarName = "FocusUnderlineBar";

    public static void Register()
    {
        // the focus of the text box itself, not of an element within it
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((sender, e) =>
            {
                if (e.NewFocus == sender)
                    Animate((TextBox)sender, true);
            }));
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.LostKeyboardFocusEvent,
            new KeyboardFocusChangedEventHandler((sender, e) =>
            {
                if (e.OldFocus == sender)
                    Animate((TextBox)sender, false);
            }));
    }

    private static void Animate(TextBox textBox, bool focused)
    {
        // found when focused, as a change of the theme gives the text box a new template
        if (FindBar(textBox, create: focused) is not { RenderTransform: ScaleTransform scale } bar)
            return;

        if (focused)
        {
            // a fade out still under way would hide the bar until its end
            bar.BeginAnimation(UIElement.OpacityProperty, null);
            bar.Opacity = 1;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(0, 1, Motion.Normal) { EasingFunction = Motion.Ease });
        }
        else
        {
            // fades in place, the next focused box draws the eye; the fade starts from where the bar is, as
            // without From it would start from the base value, which is already 0 when the fade runs
            double shown = bar.Opacity;
            bar.Opacity = 0;
            bar.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(shown, 0, Motion.Fast) { FillBehavior = FillBehavior.Stop });
        }
    }

    private static Border? FindBar(TextBox textBox, bool create)
    {
        if (textBox.Template?.FindName("ContentBorder", textBox) is not Border { Parent: Grid grid })
            return null;

        foreach (var child in grid.Children)
        {
            if (child is Border { Name: BarName } existing)
                return existing;
        }

        if (!create)
            return null;

        // inside the rounded corners of the border, over its bottom edge
        var bar = new Border
        {
            Name = BarName,
            Height = 2,
            Margin = new Thickness(2, 0, 2, 0),
            CornerRadius = new CornerRadius(0, 0, 2, 2),
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Opacity = 0,
            RenderTransformOrigin = new Point(0.5, 0.5),
            RenderTransform = new ScaleTransform(0, 1),
        };
        bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush");
        Grid.SetColumnSpan(bar, System.Math.Max(1, grid.ColumnDefinitions.Count));
        grid.Children.Add(bar);
        return bar;
    }
}
