using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DrawingColor = System.Drawing.Color;
using WpfBrush = System.Windows.Media.Brush;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfContextMenu = System.Windows.Controls.ContextMenu;
using WpfControl = System.Windows.Controls.Control;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfHorizontalAlignment = System.Windows.HorizontalAlignment;
using WpfMenuItem = System.Windows.Controls.MenuItem;

namespace DeskNote;

internal static class ContextMenuTheme
{
    private static readonly WpfFontFamily MenuFont = new("Microsoft YaHei UI");
    private static readonly DependencyProperty ThemeKeyProperty = DependencyProperty.RegisterAttached(
        "ThemeKey",
        typeof(string),
        typeof(ContextMenuTheme),
        new PropertyMetadata(null));

    public static void Apply(
        WpfContextMenu menu,
        DrawingColor paper,
        DrawingColor ink,
        DrawingColor muted,
        DrawingColor hover)
    {
        var themeKey = $"{paper.ToArgb():X8}|{ink.ToArgb():X8}|{muted.ToArgb():X8}|{hover.ToArgb():X8}";
        if (string.Equals(menu.GetValue(ThemeKeyProperty) as string, themeKey, StringComparison.Ordinal))
        {
            return;
        }

        var background = ToBrush(paper);
        var foreground = ToBrush(ink);
        var mutedForeground = ToBrush(muted);
        var hoverBackground = ToBrush(hover);
        var border = ToBrush(Blend(paper, ink, 0.14));

        menu.Background = background;
        menu.Foreground = foreground;
        menu.BorderBrush = border;
        menu.BorderThickness = new Thickness(1);
        menu.Padding = new Thickness(3);
        menu.FontFamily = MenuFont;
        menu.FontSize = 14;
        menu.HasDropShadow = true;
        menu.SnapsToDevicePixels = true;
        menu.UseLayoutRounding = true;
        menu.Template = CreateContextMenuTemplate();

        var itemStyle = CreateMenuItemStyle(foreground, mutedForeground, hoverBackground);
        var separatorStyle = CreateSeparatorStyle(border);
        foreach (var item in menu.Items)
        {
            switch (item)
            {
                case WpfMenuItem menuItem:
                    menuItem.Style = itemStyle;
                    break;
                case Separator separator:
                    separator.Style = separatorStyle;
                    break;
            }
        }

        menu.SetValue(ThemeKeyProperty, themeKey);
    }

    private static ControlTemplate CreateContextMenuTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border), "MenuBorder");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(WpfControl.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(WpfControl.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(WpfControl.BorderThicknessProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(WpfControl.PaddingProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);

        var scrollViewer = new FrameworkElementFactory(typeof(ScrollViewer), "MenuScrollViewer");
        scrollViewer.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
        scrollViewer.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
        scrollViewer.SetValue(ScrollViewer.CanContentScrollProperty, false);

        var items = new FrameworkElementFactory(typeof(ItemsPresenter));
        scrollViewer.AppendChild(items);
        border.AppendChild(scrollViewer);

        return new ControlTemplate(typeof(WpfContextMenu))
        {
            VisualTree = border,
        };
    }

    private static Style CreateMenuItemStyle(
        WpfBrush foreground,
        WpfBrush mutedForeground,
        WpfBrush hoverBackground)
    {
        var border = new FrameworkElementFactory(typeof(Border), "ItemBorder");
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(WpfControl.BackgroundProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(WpfControl.PaddingProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
        border.SetValue(Border.SnapsToDevicePixelsProperty, true);

        var header = new FrameworkElementFactory(typeof(ContentPresenter));
        header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        header.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        header.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        header.SetValue(TextElement.ForegroundProperty, new TemplateBindingExtension(WpfControl.ForegroundProperty));
        border.AppendChild(header);

        var template = new ControlTemplate(typeof(WpfMenuItem))
        {
            VisualTree = border,
        };

        var highlighted = new Trigger
        {
            Property = WpfMenuItem.IsHighlightedProperty,
            Value = true,
        };
        highlighted.Setters.Add(new Setter(Border.BackgroundProperty, hoverBackground, "ItemBorder"));
        template.Triggers.Add(highlighted);

        var disabled = new Trigger
        {
            Property = UIElement.IsEnabledProperty,
            Value = false,
        };
        disabled.Setters.Add(new Setter(WpfControl.ForegroundProperty, mutedForeground));
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.55));
        template.Triggers.Add(disabled);

        var style = new Style(typeof(WpfMenuItem));
        style.Setters.Add(new Setter(WpfControl.BackgroundProperty, WpfBrushes.Transparent));
        style.Setters.Add(new Setter(WpfControl.ForegroundProperty, foreground));
        style.Setters.Add(new Setter(WpfControl.FontFamilyProperty, MenuFont));
        style.Setters.Add(new Setter(WpfControl.FontSizeProperty, 14d));
        style.Setters.Add(new Setter(WpfControl.PaddingProperty, new Thickness(12, 5, 18, 5)));
        style.Setters.Add(new Setter(
            WpfControl.HorizontalContentAlignmentProperty,
            WpfHorizontalAlignment.Left));
        style.Setters.Add(new Setter(WpfControl.TemplateProperty, template));
        return style;
    }

    private static Style CreateSeparatorStyle(WpfBrush border)
    {
        var line = new FrameworkElementFactory(typeof(Border));
        line.SetValue(Border.BackgroundProperty, border);
        line.SetValue(FrameworkElement.HeightProperty, 1d);
        line.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 4, 8, 4));
        line.SetValue(UIElement.SnapsToDevicePixelsProperty, true);

        var style = new Style(typeof(Separator));
        style.Setters.Add(new Setter(WpfControl.TemplateProperty, new ControlTemplate(typeof(Separator))
        {
            VisualTree = line,
        }));
        return style;
    }

    private static DrawingColor Blend(DrawingColor from, DrawingColor to, double amount) =>
        DrawingColor.FromArgb(
            Mix(from.R, to.R, amount),
            Mix(from.G, to.G, amount),
            Mix(from.B, to.B, amount));

    private static int Mix(byte from, byte to, double amount) =>
        (int)Math.Round(from + (to - from) * amount);

    private static SolidColorBrush ToBrush(DrawingColor color)
    {
        var brush = new SolidColorBrush(WpfColor.FromRgb(color.R, color.G, color.B));
        brush.Freeze();
        return brush;
    }
}
