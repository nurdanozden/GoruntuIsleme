using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GoruntuIsleme.Models;
using GoruntuIsleme.ViewModels;

namespace GoruntuIsleme.Views.Controls;

/// <summary>
/// Gri, R, G, B histogramlarını üst üste çizen hafif grafik. Fareyle üzerine gelince değeri ve sayımları
/// gösterir; sol tık alt sınır, sağ tık üst sınır olarak <see cref="PickCommand"/>'ı çalıştırır.
/// Seçili sınırlar (<see cref="Markers"/>) dikey kesikli çizgilerle gösterilir.
/// </summary>
public sealed class HistogramChart : FrameworkElement
{
    private const double PadLeft = 10;
    private const double PadRight = 10;
    private const double PadTop = 24;
    private const double PadBottom = 18;
    private const int Bins = HistogramData.Bins;

    private static readonly Typeface Typeface = new("Segoe UI");
    private static readonly Brush TextBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x6B, 0x6B, 0x76)));
    private static readonly Brush TextStrongBrush = Frozen(new SolidColorBrush(Color.FromRgb(0x1D, 0x1D, 0x22)));
    private static readonly Pen GridPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xF1))), 1));
    private static readonly Pen AxisPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0xD9, 0xD9, 0xDF))), 1));
    private static readonly Pen HoverPen = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromArgb(0x70, 0x1D, 0x1D, 0x22))), 1));

    public static readonly DependencyProperty HistogramProperty = Register(nameof(Histogram), typeof(HistogramData), null);
    public static readonly DependencyProperty ShowGrayProperty = Register(nameof(ShowGray), typeof(bool), true);
    public static readonly DependencyProperty ShowRedProperty = Register(nameof(ShowRed), typeof(bool), false);
    public static readonly DependencyProperty ShowGreenProperty = Register(nameof(ShowGreen), typeof(bool), false);
    public static readonly DependencyProperty ShowBlueProperty = Register(nameof(ShowBlue), typeof(bool), false);
    public static readonly DependencyProperty UseLogScaleProperty = Register(nameof(UseLogScale), typeof(bool), false);
    public static readonly DependencyProperty MarkersProperty = Register(nameof(Markers), typeof(IReadOnlyList<HistogramMarker>), null);

    public static readonly DependencyProperty PickCommandProperty = DependencyProperty.Register(
        nameof(PickCommand), typeof(ICommand), typeof(HistogramChart), new PropertyMetadata(null));

    private int? _hoverValue;

    public HistogramChart()
    {
        Cursor = Cursors.Cross;
    }

    public HistogramData? Histogram { get => (HistogramData?)GetValue(HistogramProperty); set => SetValue(HistogramProperty, value); }
    public bool ShowGray { get => (bool)GetValue(ShowGrayProperty); set => SetValue(ShowGrayProperty, value); }
    public bool ShowRed { get => (bool)GetValue(ShowRedProperty); set => SetValue(ShowRedProperty, value); }
    public bool ShowGreen { get => (bool)GetValue(ShowGreenProperty); set => SetValue(ShowGreenProperty, value); }
    public bool ShowBlue { get => (bool)GetValue(ShowBlueProperty); set => SetValue(ShowBlueProperty, value); }
    public bool UseLogScale { get => (bool)GetValue(UseLogScaleProperty); set => SetValue(UseLogScaleProperty, value); }
    public IReadOnlyList<HistogramMarker>? Markers { get => (IReadOnlyList<HistogramMarker>?)GetValue(MarkersProperty); set => SetValue(MarkersProperty, value); }
    public ICommand? PickCommand { get => (ICommand?)GetValue(PickCommandProperty); set => SetValue(PickCommandProperty, value); }

    public static Color ChannelColor(HistogramChannel channel) => channel switch
    {
        HistogramChannel.Red => Color.FromRgb(0xE5, 0x48, 0x4D),
        HistogramChannel.Green => Color.FromRgb(0x30, 0xA4, 0x6C),
        HistogramChannel.Blue => Color.FromRgb(0x3E, 0x63, 0xDD),
        _ => Color.FromRgb(0x55, 0x55, 0x5F),
    };

    private Rect PlotArea => new(
        PadLeft, PadTop,
        Math.Max(0, ActualWidth - PadLeft - PadRight),
        Math.Max(0, ActualHeight - PadTop - PadBottom));

    private IEnumerable<HistogramChannel> VisibleChannels()
    {
        if (ShowGray) yield return HistogramChannel.Luminance;
        if (ShowRed) yield return HistogramChannel.Red;
        if (ShowGreen) yield return HistogramChannel.Green;
        if (ShowBlue) yield return HistogramChannel.Blue;
    }

    protected override void OnRender(DrawingContext dc)
    {
        // Şeffaf zemin: boş alanlarda da fare olayları alınsın.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));

        var plot = PlotArea;
        if (plot.Width < 20 || plot.Height < 20)
        {
            return;
        }

        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Izgara ve eksen etiketleri
        foreach (int v in new[] { 0, 64, 128, 192, 255 })
        {
            double x = XOf(v, plot);
            dc.DrawLine(GridPen, new Point(x, plot.Top), new Point(x, plot.Bottom));
            var label = Text(v.ToString(CultureInfo.CurrentCulture), 10.5, TextBrush, pixelsPerDip);
            double lx = Math.Clamp(x - label.Width / 2, 0, ActualWidth - label.Width);
            dc.DrawText(label, new Point(lx, plot.Bottom + 3));
        }
        dc.DrawLine(AxisPen, new Point(plot.Left, plot.Bottom), new Point(plot.Right, plot.Bottom));

        if (Histogram is not { } data)
        {
            var empty = Text("Histogram için bir görsel yükleyin", 12, TextBrush, pixelsPerDip);
            dc.DrawText(empty, new Point(plot.Left + (plot.Width - empty.Width) / 2, plot.Top + (plot.Height - empty.Height) / 2));
            return;
        }

        var channels = VisibleChannels().ToList();
        double max = 0;
        foreach (var channel in channels)
        {
            var bins = data[channel];
            for (int i = 0; i < Bins; i++)
            {
                max = Math.Max(max, Scale(bins[i]));
            }
        }

        if (max > 0)
        {
            foreach (var channel in channels)
            {
                DrawChannel(dc, data[channel], channel, plot, max);
            }
        }

        DrawMarkers(dc, plot, pixelsPerDip);

        if (_hoverValue is { } hv)
        {
            double x = XOf(hv, plot);
            dc.DrawLine(HoverPen, new Point(x, plot.Top), new Point(x, plot.Bottom));

            var parts = new List<string> { $"Değer {hv}" };
            parts.AddRange(channels.Select(c => $"{HistogramViewModel.ChannelName(c)} {data[c][hv].ToString("N0", CultureInfo.CurrentCulture)}"));
            dc.DrawText(Text(string.Join("   ", parts), 11, TextStrongBrush, pixelsPerDip), new Point(plot.Left, 4));
        }
    }

    private void DrawChannel(DrawingContext dc, IReadOnlyList<int> bins, HistogramChannel channel, Rect plot, double max)
    {
        var color = ChannelColor(channel);
        var fill = Frozen(new SolidColorBrush(Color.FromArgb(channel == HistogramChannel.Luminance ? (byte)0x45 : (byte)0x38, color.R, color.G, color.B)));
        var stroke = Frozen(new Pen(Frozen(new SolidColorBrush(color)), 1.2) { LineJoin = PenLineJoin.Round });

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(new Point(XOf(0, plot), plot.Bottom), isFilled: true, isClosed: true);
            for (int i = 0; i < Bins; i++)
            {
                ctx.LineTo(new Point(XOf(i, plot), plot.Bottom - Scale(bins[i]) / max * plot.Height), isStroked: true, isSmoothJoin: false);
            }
            ctx.LineTo(new Point(XOf(Bins - 1, plot), plot.Bottom), isStroked: false, isSmoothJoin: false);
        }
        geometry.Freeze();
        dc.DrawGeometry(fill, stroke, geometry);
    }

    private void DrawMarkers(DrawingContext dc, Rect plot, double pixelsPerDip)
    {
        if (Markers is not { Count: > 0 } markers)
        {
            return;
        }

        foreach (var marker in markers)
        {
            var color = marker.Channel == HistogramChannel.Luminance ? Color.FromRgb(0x5E, 0x6A, 0xD2) : ChannelColor(marker.Channel);
            var brush = Frozen(new SolidColorBrush(color));
            var pen = Frozen(new Pen(brush, 1.5) { DashStyle = new DashStyle([4, 3], 0) });

            double x = XOf(marker.Value, plot);
            dc.DrawLine(pen, new Point(x, plot.Top - 6), new Point(x, plot.Bottom));

            // Etiket: alt sınır çizginin sağında, üst sınır solunda (yan yana sınırlar çakışmasın).
            var label = Text($"{marker.Label} {marker.Value}", 10.5, Brushes.White, pixelsPerDip);
            double w = label.Width + 8;
            double h = label.Height + 2;
            double left = marker.IsLow ? x + 2 : x - 2 - w;
            left = Math.Clamp(left, 0, Math.Max(0, ActualWidth - w));
            double top = plot.Top - 6 + (marker.Channel == HistogramChannel.Luminance ? 0 : ((int)marker.Channel - 1) * (h + 1));
            dc.DrawRoundedRectangle(brush, null, new Rect(left, top, w, h), 3, 3);
            dc.DrawText(label, new Point(left + 4, top + 1));
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int? value = Histogram is null ? null : ValueAt(e.GetPosition(this).X);
        if (value != _hoverValue)
        {
            _hoverValue = value;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hoverValue = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Pick(e, isLow: true);
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        Pick(e, isLow: false);
    }

    private void Pick(MouseButtonEventArgs e, bool isLow)
    {
        if (Histogram is null || PickCommand is not { } command)
        {
            return;
        }

        var pick = new HistogramPick(ValueAt(e.GetPosition(this).X), isLow);
        if (command.CanExecute(pick))
        {
            command.Execute(pick);
        }
        e.Handled = true;
    }

    private double Scale(int count) => UseLogScale ? Math.Log10(1 + count) : count;

    private static double XOf(int value, Rect plot) => plot.Left + (value + 0.5) * plot.Width / Bins;

    private int ValueAt(double x)
    {
        var plot = PlotArea;
        return plot.Width <= 0 ? 0 : Math.Clamp((int)((x - plot.Left) / plot.Width * Bins), 0, Bins - 1);
    }

    private static FormattedText Text(string text, double size, Brush brush, double pixelsPerDip) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Typeface, size, brush, pixelsPerDip);

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static DependencyProperty Register(string name, Type type, object? defaultValue) =>
        DependencyProperty.Register(name, type, typeof(HistogramChart),
            new FrameworkPropertyMetadata(defaultValue, FrameworkPropertyMetadataOptions.AffectsRender));
}
