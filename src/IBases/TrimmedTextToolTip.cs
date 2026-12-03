using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace IBases;

/// <summary>
/// Shows <see cref="TextBlock.Text"/> as ToolTip only when CharacterEllipsis has truncated it.
/// </summary>
public static class TrimmedTextToolTip
{
    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(TrimmedTextToolTip),
            new PropertyMetadata(false, OnIsEnabledChanged));

    private static readonly DependencyProperty TextDescriptorProperty =
        DependencyProperty.RegisterAttached(
            "TextDescriptor",
            typeof(DependencyPropertyDescriptor),
            typeof(TrimmedTextToolTip),
            new PropertyMetadata(null));

    public static bool GetIsEnabled(DependencyObject obj)
        => (bool)obj.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject obj, bool value)
        => obj.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb)
            return;

        if ((bool)e.NewValue)
        {
            tb.SizeChanged += OnLayoutAffecting;
            tb.Loaded += OnLayoutAffecting;
            var desc = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
            if (desc != null)
            {
                desc.AddValueChanged(tb, OnLayoutAffecting);
                tb.SetValue(TextDescriptorProperty, desc);
            }

            Update(tb);
        }
        else
        {
            tb.SizeChanged -= OnLayoutAffecting;
            tb.Loaded -= OnLayoutAffecting;
            if (tb.GetValue(TextDescriptorProperty) is DependencyPropertyDescriptor desc)
            {
                desc.RemoveValueChanged(tb, OnLayoutAffecting);
                tb.ClearValue(TextDescriptorProperty);
            }

            tb.ToolTip = null;
        }
    }

    private static void OnLayoutAffecting(object? sender, EventArgs e)
    {
        if (sender is TextBlock tb)
            Update(tb);
    }

    private static void Update(TextBlock tb)
    {
        if (tb.TextTrimming == TextTrimming.None
            || string.IsNullOrEmpty(tb.Text)
            || tb.ActualWidth <= 0)
        {
            tb.ToolTip = null;
            return;
        }

        var dpi = VisualTreeHelper.GetDpi(tb).PixelsPerDip;
        var formatted = new FormattedText(
            tb.Text,
            CultureInfo.CurrentUICulture,
            tb.FlowDirection,
            new Typeface(tb.FontFamily, tb.FontStyle, tb.FontWeight, tb.FontStretch),
            tb.FontSize,
            Brushes.Black,
            dpi);

        tb.ToolTip = formatted.Width > tb.ActualWidth + 0.5 ? tb.Text : null;
    }
}
