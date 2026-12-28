using GitCodeSearch.Model;
using Microsoft.Win32;
using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

#pragma warning disable WPF0001 // ThemeMode is marked as experimental
#pragma warning disable CA1416 // This call site is reachable on all platforms. '{0}' is only supported on: 'windows'.

namespace GitCodeSearch.Utilities;

internal static class ThemeManager
{
    public const string AutoPreviewTheme = "auto";

    /// <summary>
    /// <see cref="Settings.AccentColor"/> of the Windows accent color.
    /// </summary>
    public const string SystemAccent = "system";

    private const string PaletteSuffix = "Palette.xaml";

    private static bool _isApplied;
    private static AppTheme _theme;
    private static ResourceDictionary? _compactFluentResources;
    private static ResourceDictionary? _accentResources;
    private static ResourceDictionary? _listSelectionResources;

    /// <summary>
    /// The accent shown now, applied again to the palette of a new theme.
    /// </summary>
    private static string _accent = string.Empty;

    public static bool IsDark { get; private set; }

    /// <summary>
    /// The theme was switched, in the settings or by Windows for <see cref="AppTheme.System"/>;
    /// colors computed from its resources, such as the file colors, are out of date.
    /// </summary>
    public static event Action? ThemeChanged;

    /// <summary>
    /// Monaco theme for previews; "auto" follows the application theme.
    /// </summary>
    public static string PreviewTheme => _previewTheme == AutoPreviewTheme
        ? (IsDark ? "vs-dark" : "vs")
        : _previewTheme;

    private static string _previewTheme = AutoPreviewTheme;

    public static void ApplyAppearance(Settings settings)
    {
        _previewTheme = settings.PreviewTheme;
        FileColors.Update(settings.FileColors, settings.OtherFilesColor);
        Apply(settings.Theme);
        ApplyAccent(settings.AccentColor);
    }

    public static void Initialize(Settings settings)
    {
        EventManager.RegisterClassHandler(typeof(TextBox), FrameworkElement.LoadedEvent, new RoutedEventHandler(CompactFluentTemplatePart));
        EventManager.RegisterClassHandler(typeof(TabItem), FrameworkElement.SizeChangedEvent, new RoutedEventHandler(CompactFluentTemplatePart));
        // the root of the template of a combo box item: Loaded does not come to a class handler alone, and the item keeps
        // its size when a new theme gives it a new template, so only the size of the root tells of each new template
        EventManager.RegisterClassHandler(typeof(Grid), FrameworkElement.SizeChangedEvent, new RoutedEventHandler(CompactFluentTemplatePart));
        FocusUnderline.Register();

        ApplyAppearance(settings);

        SystemEvents.UserPreferenceChanged += (s, e) =>
        {
            if (e.Category != UserPreferenceCategory.General)
                return;

            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (_theme == AppTheme.System)
                    Apply(AppTheme.System);

                // the Windows accent color was perhaps changed
                if (_accent == SystemAccent)
                    ApplyAccent(SystemAccent);
            });
        };
    }

    /// <summary>
    /// Both themes use the Fluent theme for the standard controls, so combo boxes and text boxes look the same in both.
    /// </summary>
    public static void Apply(AppTheme theme)
    {
        // in a test
        if (Application.Current == null)
            return;

        _theme = theme;
        bool dark = theme == AppTheme.Dark || (theme == AppTheme.System && IsSystemDark());
        if (_isApplied && dark == IsDark)
            return;

        _isApplied = true;
        IsDark = dark;
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var palette = new ResourceDictionary { Source = new Uri($"pack://application:,,,/GitCodeSearch;component/Themes/{(dark ? "Dark" : "Light")}{PaletteSuffix}") };
        var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.EndsWith(PaletteSuffix, StringComparison.Ordinal) == true);

        if (current == null)
            dictionaries.Insert(0, palette);
        else
            dictionaries[dictionaries.IndexOf(current)] = palette;

        // its shades depend on the theme
        ApplyAccent(_accent);

        if (_compactFluentResources != null)
            dictionaries.Remove(_compactFluentResources);

        // the derived styles are based on the Fluent styles of the theme just applied
        _compactFluentResources = CreateCompactFluentResources();
        dictionaries.Add(_compactFluentResources);

        // after the compact resources, which are added last
        ApplyListSelection(Application.Current);

        ThemeChanged?.Invoke();
    }

    /// <summary>
    /// Shows the accent color instead of the blue of the palette; an empty or invalid one brings the blue back.
    /// </summary>
    /// <param name="accent">"#RRGGBB", <see cref="SystemAccent"/> or empty, see <see cref="Settings.AccentColor"/>.</param>
    public static void ApplyAccent(string? accent)
    {
        _accent = accent ?? string.Empty;

        if (Application.Current is not { } application)
            return;

        ApplyAccentResources(application.Resources.MergedDictionaries);
        ApplyListSelection(application);
    }

    private static void ApplyAccentResources(Collection<ResourceDictionary> dictionaries)
    {

        if (_accentResources != null)
        {
            dictionaries.Remove(_accentResources);
            _accentResources = null;
        }

        if (!TryGetAccentColor(_accent, out var color))
            return;

        var palette = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.EndsWith(PaletteSuffix, StringComparison.Ordinal) == true);
        var background = (palette?["CardBrush"] as SolidColorBrush)?.Color ?? (IsDark ? Colors.Black : Colors.White);
        var shades = AccentPalette.Create(color, IsDark, background);

        _accentResources = new ResourceDictionary
        {
            ["AccentBrush"] = CreateBrush(shades.Accent),
            ["AccentBorderBrush"] = CreateBrush(shades.Border),
            ["AccentHoverBrush"] = CreateBrush(shades.Hover),
            ["AccentPressedBrush"] = CreateBrush(shades.Pressed),
            ["FocusBrush"] = CreateBrush(shades.Focus),
            ["SelectionBrush"] = CreateBrush(shades.Selection),
            ["OnAccentBrush"] = CreateBrush(shades.OnAccent),
        };

        // right after the palette, whose keys it overrides
        int index = palette == null ? 0 : dictionaries.IndexOf(palette) + 1;
        dictionaries.Insert(index, _accentResources);
    }

    /// <summary>
    /// The selected item of the Fluent ListBoxItem is the solid accent, on which the colored text of the search results is hard to read;
    /// a faint shade of the accent keeps every color of the text readable. Merged last, after the Fluent dictionary, whose keys it overrides.
    /// </summary>
    private static void ApplyListSelection(Application application)
    {
        var dictionaries = application.Resources.MergedDictionaries;

        if (_listSelectionResources != null)
            dictionaries.Remove(_listSelectionResources);

        if (application.TryFindResource("AccentBrush") is not SolidColorBrush accent
            || application.TryFindResource("CardBrush") is not SolidColorBrush card
            || application.TryFindResource("ForegroundBrush") is not SolidColorBrush foreground)
        {
            _listSelectionResources = null;
            return;
        }

        var shades = AccentPalette.Create(accent.Color, IsDark, card.Color);

        // the keys of the Fluent ListBoxItem template
        _listSelectionResources = new ResourceDictionary
        {
            ["ListBoxItemSelectedBackgroundThemeBrush"] = CreateBrush(shades.ItemSelection),
            ["ListBoxItemSelectedBackgroundPointerOverThemeBrush"] = CreateBrush(shades.ItemSelectionHover),
            ["ListBoxItemSelectedForegroundThemeBrush"] = CreateBrush(foreground.Color),
        };
        dictionaries.Add(_listSelectionResources);
    }

    private static SolidColorBrush CreateBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// The color of an accent setting; false for the blue of the theme.
    /// </summary>
    public static bool TryGetAccentColor(string? accent, out Color color)
    {
        color = default;

        if (string.IsNullOrWhiteSpace(accent))
            return false;

        if (accent == SystemAccent)
        {
            color = SystemColors.AccentColor;
            return true;
        }

        return FileColors.TryParseColor(accent, out color);
    }

    /// <summary>
    /// Overrides the touch friendly Fluent sizes with the classic ones, so both themes have the same layout.
    /// Must be merged after the Fluent dictionary.
    /// </summary>
    private static ResourceDictionary CreateCompactFluentResources()
    {
        var resources = new ResourceDictionary
        {
            ["ControlContentThemeFontSize"] = SystemFonts.MessageFontSize,
            ["ContentControlFontSize"] = SystemFonts.MessageFontSize,
            ["DefaultDataGridFontSize"] = SystemFonts.MessageFontSize,
            ["TextControlThemeMinHeight"] = 0d,
            ["TextControlThemePadding"] = new Thickness(2, 0, 2, 0),
            ["ComboBoxPadding"] = new Thickness(6, 3, 5, 3),
            ["ComboBoxEditableTextPadding"] = new Thickness(4, 2, 30, 2),
            ["ComboBoxItemContentMargin"] = new Thickness(6, 2, 6, 2),
            ["ListBoxItemPadding"] = new Thickness(4, 1, 4, 1),
            ["ListViewItemPadding"] = new Thickness(4, 1, 4, 1),
            ["ListViewItemMinHeight"] = 0d,
            ["DataGridColumnHeaderMinHeight"] = 0d,
            ["GridViewColumnHeaderMinHeight"] = 0d,
            ["StatusBarItemPadding"] = new Thickness(3),
            // a focused text box keeps its border, the line of the accent under it is drawn by FocusUnderline
            ["TextControlBorderBrushFocused"] = Application.Current.TryFindResource("TextControlElevationBorderBrush"),
            ["TextControlBorderThemeThicknessFocused"] = Application.Current.TryFindResource("TextControlBorderThemeThickness"),
        };

        // these Fluent styles set the sizes directly instead of through resources
        AddDerivedStyle(resources, GridView.GridViewItemContainerStyleKey, typeof(ListViewItem), new Setter(FrameworkElement.MinHeightProperty, 0d));
        AddDerivedStyle(resources, typeof(StatusBar), typeof(StatusBar), new Setter(Control.PaddingProperty, new Thickness(0)));
        AddDerivedStyle(resources, typeof(DataGridCell), typeof(DataGridCell), new Setter(FrameworkElement.MinHeightProperty, 0d));
        AddDerivedStyle(resources, typeof(DataGridColumnHeader), typeof(DataGridColumnHeader),
            new Setter(FrameworkElement.MinHeightProperty, 0d), new Setter(Control.PaddingProperty, new Thickness(4, 3, 4, 4)));

        return resources;

        static void AddDerivedStyle(ResourceDictionary resources, object key, Type type, params Setter[] setters)
        {
            var style = new Style(type, Application.Current.TryFindResource(key) as Style);
            foreach (var setter in setters)
                style.Setters.Add(setter);
            resources[key] = style;
        }
    }

    /// <summary>
    /// Fixes the sizes hardcoded in the Fluent templates; template parts are recreated on a theme switch,
    /// so the fix runs again for the new theme. Also gives an item of a combo box a background, see below.
    /// </summary>
    private static void CompactFluentTemplatePart(object sender, RoutedEventArgs e)
    {
        switch (sender)
        {
            case TextBox { Name: "PART_EditableTextBox", TemplatedParent: ComboBox } textBox:
                textBox.Padding = new Thickness(6, 2, 30, 2);
                break;
            case TabItem tabItem when tabItem.Template?.FindName("Border", tabItem) is Border { MinHeight: > 0 } border:
                border.MinHeight = 0;
                border.Padding = new Thickness(6, 2.5, 6, 2.5);
                break;
            // the Fluent item has no background until it is highlighted, so only its text took the mouse: the item
            // was highlighted and chosen only over the text, e.g. hardly at all for the short "(local)" of the branches.
            // The root of the template is clear in place of its border, whose background the highlight sets.
            case Grid { TemplatedParent: ComboBoxItem item, Background: null } root when VisualTreeHelper.GetParent(root) == item:
                root.Background = Brushes.Transparent;
                break;
        }
    }

    private static bool IsSystemDark()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }
}
