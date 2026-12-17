using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

// 跟桌宠聊天的小输入框（和 Mac 版 ChatBox.swift 一样）：在它身边冒出来，回车发送，Esc 或点别处收起。
// 它的回答不在这里，在它头顶的气泡里一个字一个字地出来

/// 输入框的状态
public sealed class ChatModel
{
    string petName = "", text = "";
    bool waiting;
    ImageSource? head;
    string? note, noteAction;

    public string PetName { get => petName; set { petName = value; Notify(); } }
    /// 在和谁聊：它的头像（内置团子换了造型，开着的输入框也跟着换）
    public ImageSource? Head { get => head; set { if (!ReferenceEquals(head, value)) { head = value; Notify(); } } }
    /// 框里正在打的字（界面改它不重搭，只有 App 改的时候才通知）
    public string Text { get => text; set { if (text != value) { text = value; Notify(); } } }
    internal void Typed(string t) => text = t;
    /// 在等它回话（这时不能再发）
    public bool Waiting { get => waiting; set { if (waiting != value) { waiting = value; Notify(); } } }
    /// 下面一行小字（「用的是内置台词」「还没填 Key」）；null = 不显示
    public string? Note { get => note; set { if (note != value) { note = value; Notify(); } } }
    /// 小字旁边的按钮（「去设置」）；null = 没有
    public string? NoteAction { get => noteAction; set { if (noteAction != value) { noteAction = value; Notify(); } } }

    /// 发出去一句（已经整理过：去空白、截短）
    public Action<string> OnSend = _ => { };
    public Action OnNoteAction = () => { };
    public Action OnClose = () => { };
    public event Action? Changed;
    void Notify() => Changed?.Invoke();

    public bool CanSend => !waiting && ChatLog.Clean(text) != null;

    public void Send()
    {
        if (waiting || ChatLog.Clean(text) is not { } t) return;
        text = "";
        Notify();
        OnSend(t);
    }
}

/// 输入框本身（窗口在 App 里：贴着桌宠，不出现在任务栏）
public sealed class ChatBox
{
    /// 和 Mac 一样宽（英文、韩文的提示放得下）
    public const double Width = 320;
    readonly ChatModel m;
    readonly Border root = new();
    TextBox? input;

    public ChatBox(ChatModel model)
    {
        m = model;
        m.Changed += Rebuild;
        Rebuild();
    }

    public FrameworkElement View => root;
    public TextBox? Input => input;

    /// 光标放进输入框
    public void FocusInput()
    {
        if (input == null) return;
        input.Focus();
        Keyboard.Focus(input);
        input.CaretIndex = input.Text.Length;
    }

    void Rebuild()
    {
        bool hadFocus = input?.IsKeyboardFocusWithin == true;
        var sp = new StackPanel();
        // 输入那一行：左边是聊天对象的头像，整行一块浅色圆角底（Mac StickerPalette.soft）
        var row = new DockPanel { Height = 50 };
        var rowBack = new Border
        {
            Background = DP.B(StickerPanelView.Pal.Soft), CornerRadius = new CornerRadius(17),
            Padding = new Thickness(8, 0, 10, 0), Child = row,
        };
        var av = UI.Avatar(m.Head, 34);
        av.VerticalAlignment = VerticalAlignment.Center;
        av.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(av, Dock.Left);
        row.Children.Add(av);
        FrameworkElement right;
        if (m.Waiting)
        {
            right = Dots();
            AutomationProperties.SetName(right, Text.One("talk.chatBox.thinking", ("名字", m.PetName)));
        }
        else
        {
            bool can = m.CanSend;
            var circle = new Border
            {
                Width = 27, Height = 27, CornerRadius = new CornerRadius(13.5),
                Background = DP.B(can ? StickerPanelView.Pal.Key : DP.Ink3.Opacity(0.35)),
                Child = UI.Icon("paperplane.fill", 12, StickerPanelView.Pal.OnKey),
            };
            var send = new Button { Content = circle, Template = PlainTemplate(), Cursor = Cursors.Hand, IsEnabled = can, Focusable = false };
            send.ToolTip = Text.One("talk.chatBox.sendHelp");
            AutomationProperties.SetName(send, Text.One("talk.chatBox.send"));
            send.Click += (_, _) => m.Send();
            right = send;
        }
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(right, Dock.Right);
        row.Children.Add(right);

        var box = new TextBox
        {
            Text = m.Text, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
            FontFamily = DP.BodyText.Family, FontSize = 13.5, Foreground = DP.B(DP.Ink), CaretBrush = DP.B(DP.Ink),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, Text.One("talk.chatBox.fieldLabel", ("名字", m.PetName)));
        var placeholder = UI.Label(Text.One("talk.chatBox.placeholder", ("名字", m.PetName)), Fonts.Body(13.5), DP.Ink2);
        placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(2, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Visibility = m.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) =>
        {
            bool before = m.CanSend;
            m.Typed(box.Text);
            placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (m.CanSend != before) Rebuild();     // 发送按钮亮起来 / 灰下去
        };
        box.KeyDown += (_, e) =>
        {
            // 输入法正在选字时的回车不算（交给输入法）
            if (e.Key == Key.Enter && e.ImeProcessedKey == Key.None) { m.Send(); e.Handled = true; }
        };
        var g = new Grid();
        g.Children.Add(box);
        g.Children.Add(placeholder);
        row.Children.Add(g);
        sp.Children.Add(rowBack);
        input = box;

        if (m.Note is { } note)
        {
            var dock = new DockPanel { Margin = new Thickness(10, 6, 6, 3) };
            if (m.NoteAction is { } a)
            {
                var b = UI.Button(a, ButtonKind.Ghost, ButtonSize.Small, () => m.OnNoteAction());
                b.Focusable = false;
                b.VerticalAlignment = VerticalAlignment.Center;
                b.Margin = new Thickness(6, 0, 0, 0);
                DockPanel.SetDock(b, Dock.Right);
                dock.Children.Add(b);
            }
            dock.Children.Add(UI.Label(note, DP.Caption, DP.Ink2, wrap: true, maxLines: 4));
            sp.Children.Add(dock);
        }

        root.Child = UI.GlassPanel(sp, 5);
        root.Width = Width;
        if (root.Child is Border glass) glass.CornerRadius = new CornerRadius(22);
        if (hadFocus) box.Loaded += (_, _) => FocusInput();
    }

    /// 等它回话：三个点轮流亮
    static FrameworkElement Dots()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Center };
        for (int i = 0; i < 3; i++)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 5, Height = 5, Fill = DP.B(DP.Ink2), Margin = new Thickness(1.5, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Center };
            var anim = new System.Windows.Media.Animation.DoubleAnimation(0.25, 1, TimeSpan.FromSeconds(0.45))
            {
                AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(0.15 * i),
            };
            dot.Opacity = 0.25;
            dot.BeginAnimation(UIElement.OpacityProperty, anim);
            sp.Children.Add(dot);
        }
        return sp;
    }

    static ControlTemplate PlainTemplate()
    {
        var t = new ControlTemplate(typeof(Button));
        t.VisualTree = new FrameworkElementFactory(typeof(ContentPresenter));
        return t;
    }

    /// 摆在哪（纯计算，物理像素、y 朝下）：桌宠右边（放不下就左边），竖着对准它身子中间，不出屏幕可用范围。
    /// size 含四周的阴影边 pad
    public static Rect Frame(Size size, Rect body, Rect work, double pad, double k = 1)
    {
        double gap = 4 * k, edge = 4 * k;
        double boxW = size.Width - 2 * pad;
        double x = body.Right + gap - pad;
        if (x + pad + boxW > work.Right - edge) x = body.Left - gap - boxW - pad;      // 右边放不下：放左边
        x = Math.Min(Math.Max(x, work.Left + edge - pad), work.Right - edge - boxW - pad);
        double y = body.Top + body.Height / 2 - size.Height / 2;
        y = Math.Min(Math.Max(y, work.Top + edge - pad), work.Bottom - edge - size.Height + pad);
        return new Rect(Math.Round(x), Math.Round(y), size.Width, size.Height);
    }
}
