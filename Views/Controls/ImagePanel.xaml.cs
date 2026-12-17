using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GoruntuIsleme.ViewModels;
using GoruntuIsleme.ViewModels.Infrastructure;

namespace GoruntuIsleme.Views.Controls;

/// <summary>
/// Başlık, bilgi rozeti ve boş durum gösterimi olan yeniden kullanılabilir görüntü kartı.
/// Fare olaylarını görüntünün piksel koordinatlarına çevirip <see cref="PointerCommand"/> ile bildirir
/// (piksel müfettişi ve poligon çizimi) ve isteğe bağlı olarak poligon seçimini görüntü üzerine çizer.
/// </summary>
public partial class ImagePanel : UserControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ImagePanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty BadgeTextProperty = DependencyProperty.Register(
        nameof(BadgeText), typeof(string), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty IsBadgeAccentProperty = DependencyProperty.Register(
        nameof(IsBadgeAccent), typeof(bool), typeof(ImagePanel), new PropertyMetadata(false));

    public static readonly DependencyProperty ImageSourceProperty = DependencyProperty.Register(
        nameof(ImageSource), typeof(ImageSource), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty PlaceholderTitleProperty = DependencyProperty.Register(
        nameof(PlaceholderTitle), typeof(string), typeof(ImagePanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
        nameof(PlaceholderText), typeof(string), typeof(ImagePanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty PointerCommandProperty = DependencyProperty.Register(
        nameof(PointerCommand), typeof(ICommand), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty RoiVerticesProperty = DependencyProperty.Register(
        nameof(RoiVertices), typeof(IReadOnlyList<Point>), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty IsRoiClosedProperty = DependencyProperty.Register(
        nameof(IsRoiClosed), typeof(bool), typeof(ImagePanel), new PropertyMetadata(false));

    public static readonly DependencyProperty IsRoiDrawingProperty = DependencyProperty.Register(
        nameof(IsRoiDrawing), typeof(bool), typeof(ImagePanel), new PropertyMetadata(false));

    public static readonly DependencyProperty RoiHoverPointProperty = DependencyProperty.Register(
        nameof(RoiHoverPoint), typeof(Point?), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty CanvasOverlayProperty = DependencyProperty.Register(
        nameof(CanvasOverlay), typeof(CanvasOverlayScene), typeof(ImagePanel), new PropertyMetadata(null));

    public static readonly DependencyProperty IsCanvasPickingProperty = DependencyProperty.Register(
        nameof(IsCanvasPicking), typeof(bool), typeof(ImagePanel), new PropertyMetadata(false));

    public ImagePanel()
    {
        InitializeComponent();
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? BadgeText
    {
        get => (string?)GetValue(BadgeTextProperty);
        set => SetValue(BadgeTextProperty, value);
    }

    public bool IsBadgeAccent
    {
        get => (bool)GetValue(IsBadgeAccentProperty);
        set => SetValue(IsBadgeAccentProperty, value);
    }

    public ImageSource? ImageSource
    {
        get => (ImageSource?)GetValue(ImageSourceProperty);
        set => SetValue(ImageSourceProperty, value);
    }

    public string PlaceholderTitle
    {
        get => (string)GetValue(PlaceholderTitleProperty);
        set => SetValue(PlaceholderTitleProperty, value);
    }

    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    /// <summary>Parametresi <see cref="ImagePointerInfo"/> (görüntü piksel koordinatlarında).</summary>
    public ICommand? PointerCommand
    {
        get => (ICommand?)GetValue(PointerCommandProperty);
        set => SetValue(PointerCommandProperty, value);
    }

    public IReadOnlyList<Point>? RoiVertices
    {
        get => (IReadOnlyList<Point>?)GetValue(RoiVerticesProperty);
        set => SetValue(RoiVerticesProperty, value);
    }

    public bool IsRoiClosed
    {
        get => (bool)GetValue(IsRoiClosedProperty);
        set => SetValue(IsRoiClosedProperty, value);
    }

    public bool IsRoiDrawing
    {
        get => (bool)GetValue(IsRoiDrawingProperty);
        set => SetValue(IsRoiDrawingProperty, value);
    }

    public Point? RoiHoverPoint
    {
        get => (Point?)GetValue(RoiHoverPointProperty);
        set => SetValue(RoiHoverPointProperty, value);
    }

    /// <summary>Geometrik araçların görüntü üzerine çizilecek etkileşim önizlemesi.</summary>
    public CanvasOverlayScene? CanvasOverlay
    {
        get => (CanvasOverlayScene?)GetValue(CanvasOverlayProperty);
        set => SetValue(CanvasOverlayProperty, value);
    }

    /// <summary>
    /// Fareyle seçim modu açık: imleç artı olur ve sol tuş basılıyken fare yakalanır, böylece sürükleme
    /// görüntünün dışına çıksa da Move/LeftUp olayları gelmeye devam eder.
    /// </summary>
    public bool IsCanvasPicking
    {
        get => (bool)GetValue(IsCanvasPickingProperty);
        set => SetValue(IsCanvasPickingProperty, value);
    }

    private void OnImageMouseMove(object sender, MouseEventArgs e) => Raise(ImagePointerAction.Move, e);

    private void OnImageMouseLeave(object sender, MouseEventArgs e)
    {
        if (!ImageHost.IsMouseCaptured)
        {
            Execute(new ImagePointerInfo(ImagePointerAction.Leave, 0, 0));
        }
    }

    private void OnImageMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (IsCanvasPicking)
        {
            ImageHost.CaptureMouse();
            e.Handled = true;
        }
        Raise(e.ClickCount >= 2 ? ImagePointerAction.DoubleClick : ImagePointerAction.LeftDown, e);
    }

    private void OnImageMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        // Yakalama, olay ViewModel'e iletilmeden bırakılır (ör. kırpma onay penceresi açılabilir).
        if (ImageHost.IsMouseCaptured)
        {
            ImageHost.ReleaseMouseCapture();
            e.Handled = true;
        }
        Raise(ImagePointerAction.LeftUp, e);
    }

    private void OnImageMouseRightButtonDown(object sender, MouseButtonEventArgs e) =>
        Raise(ImagePointerAction.RightDown, e);

    /// <summary>Ekran konumunu görüntü piksel koordinatına çevirir (görüntü ölçeklenmiş olsa da doğru).</summary>
    private void Raise(ImagePointerAction action, MouseEventArgs e)
    {
        if (ImageSource is not BitmapSource bitmap || ImageElement.ActualWidth <= 0 || ImageElement.ActualHeight <= 0)
        {
            return;
        }

        var position = e.GetPosition(ImageElement);
        double scale = bitmap.PixelWidth / ImageElement.ActualWidth;
        Execute(new ImagePointerInfo(
            action,
            position.X * scale,
            position.Y * bitmap.PixelHeight / ImageElement.ActualHeight,
            scale));
    }

    private void Execute(ImagePointerInfo info)
    {
        if (PointerCommand is { } command && command.CanExecute(info))
        {
            command.Execute(info);
        }
    }
}
