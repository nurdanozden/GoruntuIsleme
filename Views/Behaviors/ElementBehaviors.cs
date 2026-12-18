using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace GoruntuIsleme.Views.Behaviors;

public static class ElementBehaviors
{
    public static readonly DependencyProperty BringIntoViewWhenProperty = DependencyProperty.RegisterAttached(
        "BringIntoViewWhen", typeof(bool), typeof(ElementBehaviors), new PropertyMetadata(false, OnBringIntoViewWhenChanged));

    public static bool GetBringIntoViewWhen(DependencyObject obj) => (bool)obj.GetValue(BringIntoViewWhenProperty);

    public static void SetBringIntoViewWhen(DependencyObject obj, bool value) => obj.SetValue(BringIntoViewWhenProperty, value);

    private static void OnBringIntoViewWhenChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is FrameworkElement element && e.NewValue is true)
        {
            element.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () => element.BringIntoView());
        }
    }

    public static readonly DependencyProperty PassWheelAtEndProperty = DependencyProperty.RegisterAttached(
        "PassWheelAtEnd", typeof(bool), typeof(ElementBehaviors), new PropertyMetadata(false, OnPassWheelAtEndChanged));

    public static bool GetPassWheelAtEnd(DependencyObject obj) => (bool)obj.GetValue(PassWheelAtEndProperty);

    public static void SetPassWheelAtEnd(DependencyObject obj, bool value) => obj.SetValue(PassWheelAtEndProperty, value);

    private static void OnPassWheelAtEndChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ScrollViewer viewer)
        {
            viewer.PreviewMouseWheel -= OnPreviewMouseWheel;
            if (e.NewValue is true)
            {
                viewer.PreviewMouseWheel += OnPreviewMouseWheel;
            }
        }
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        var viewer = (ScrollViewer)sender;
        bool atEnd = e.Delta > 0 ? viewer.VerticalOffset <= 0 : viewer.VerticalOffset >= viewer.ScrollableHeight;
        if (atEnd && VisualTreeHelper.GetParent(viewer) is UIElement parent)
        {
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        }
    }
}
