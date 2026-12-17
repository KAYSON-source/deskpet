using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Tufty.UI;

/// 命中区始终由原按钮负责。只给内部文字、图标和贴纸做位移，描边层不收鼠标事件。
internal sealed class ButtonFeedback(Button button) : Adorner(button)
{
    static readonly DependencyProperty FeedbackProperty =
        DependencyProperty.RegisterAttached("Feedback", typeof(ButtonFeedback), typeof(ButtonFeedback));
    static readonly DependencyProperty LiftProperty =
        DependencyProperty.RegisterAttached("Lift", typeof(bool), typeof(ButtonFeedback));
    public static void Lift(Button b) => b.SetValue(LiftProperty, true);

    public static MultiTrigger WhenEnabled(DependencyProperty state) => new()
    {
        Conditions = { new Condition(UIElement.IsEnabledProperty, true), new Condition(state, true) }
    };

    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Button), MouseEnterEvent, new System.Windows.Input.MouseEventHandler(Attach), true);
        EventManager.RegisterClassHandler(typeof(Button), GotKeyboardFocusEvent, new System.Windows.Input.KeyboardFocusChangedEventHandler(Attach), true);
    }

    static void Attach(object sender, RoutedEventArgs args)
    {
        if (sender is not Button b || !b.IsLoaded || b.GetValue(FeedbackProperty) != null) return;
        var effect = new ButtonFeedback(b) { IsHitTestVisible = false };
        b.SetValue(FeedbackProperty, effect);
        b.MouseEnter += effect.Update;
        b.MouseLeave += effect.Update;
        b.IsEnabledChanged += effect.Enabled;
        b.Unloaded += effect.Detach;
        // 绑定可随控件一起回收，避免 DependencyPropertyDescriptor 强引用已关闭的窗口。
        effect.SetBinding(DownProperty, new System.Windows.Data.Binding(nameof(ButtonBase.IsPressed)) { Source = b });
        effect.Update(b, EventArgs.Empty);
    }

    static readonly DependencyProperty DownProperty = DependencyProperty.Register("Down", typeof(bool), typeof(ButtonFeedback),
        new PropertyMetadata(false, (d, _) => ((ButtonFeedback)d).Update(d, EventArgs.Empty)));

    AdornerLayer? layer;
    ScaleTransform? scale;
    TranslateTransform? offset;

    static ContentPresenter? Presenter(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is ContentPresenter cp) return cp;
            if (child is not Control && Presenter(child) is { } nested) return nested;
        }
        return null;
    }

    void Enabled(object sender, DependencyPropertyChangedEventArgs e) => Update(sender, EventArgs.Empty);

    internal static bool CanAnimate(bool enabled, bool clientAnimation, bool highContrast)
        => enabled && clientAnimation && !highContrast;

    internal static (double Scale, double Y) Motion(bool enabled, bool over, bool pressed, bool lift, bool animate)
        => !enabled || !animate ? (1, 0) : pressed ? (0.97, 0) : (1, over && lift ? -2 : 0);

    void Update(object? sender, EventArgs e)
    {
        bool over = button.IsEnabled && button.IsMouseOver;
        bool down = button.IsEnabled && button.IsPressed;
        bool animate = CanAnimate(button.IsEnabled, SystemParameters.ClientAreaAnimation, SystemParameters.HighContrast);
        if (over || down)
        {
            if (layer == null)
            {
                layer = AdornerLayer.GetAdornerLayer(button);
                layer?.Add(this);
            }
            InvalidateVisual();
            if (scale == null && animate && Presenter(button) is { } cp && cp.RenderTransform.Value.IsIdentity)
            {
                scale = new();
                offset = new();
                cp.RenderTransformOrigin = new Point(0.5, 0.5);
                cp.RenderTransform = new TransformGroup { Children = { scale, offset } };
            }
        }
        else { layer?.Remove(this); layer = null; }
        if (scale == null || offset == null) return;
        var (factor, dy) = Motion(button.IsEnabled, over, down, (bool)button.GetValue(LiftProperty), animate);
        void Move(Animatable target, DependencyProperty property, double value)
        {
            var from = (double)target.GetValue(property);
            target.BeginAnimation(property, null);
            target.SetValue(property, value);
            if (animate && from != value)
                target.BeginAnimation(property, new DoubleAnimation(from, value, TimeSpan.FromMilliseconds(down ? 55 : 100))
                    { FillBehavior = FillBehavior.Stop, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        }
        Move(scale, ScaleTransform.ScaleXProperty, factor);
        Move(scale, ScaleTransform.ScaleYProperty, factor);
        Move(offset, TranslateTransform.YProperty, dy);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = button.RenderSize;
        if (size.Width < 4 || size.Height < 4) return;
        var rect = new Rect(1, 1, size.Width - 2, size.Height - 2);
        var r = (bool)button.GetValue(LiftProperty) ? 18 : Math.Min(10, rect.Height / 2);
        Brush edge = SystemParameters.HighContrast ? SystemColors.HighlightBrush : DP.B(DP.Accent.Opacity(button.IsPressed ? 0.95 : 0.54));
        dc.DrawRoundedRectangle(SystemParameters.HighContrast ? null : DP.B(DP.Accent.Opacity(button.IsPressed ? 0.12 : 0.04)),
            new Pen(edge, button.IsPressed ? 2 : 1), rect, r, r);
    }

    void Detach(object sender, RoutedEventArgs e)
    {
        button.MouseEnter -= Update;
        button.MouseLeave -= Update;
        button.IsEnabledChanged -= Enabled;
        button.Unloaded -= Detach;
        System.Windows.Data.BindingOperations.ClearBinding(this, DownProperty);
        layer?.Remove(this);
        layer = null;
        if (scale != null && Presenter(button) is { } cp)
        {
            cp.ClearValue(RenderTransformProperty);
            cp.ClearValue(RenderTransformOriginProperty);
        }
        button.ClearValue(FeedbackProperty);
    }
}
