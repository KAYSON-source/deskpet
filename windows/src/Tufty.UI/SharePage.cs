using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Tufty.Core;

namespace Tufty.UI;

// 「分享」的界面（和 Mac 版 PetUI/SharePage.swift 一样）：「我的桌宠」窗口里浮起来的两张卡片——
// 分享一只（存成文件 / 复制文件去聊天窗口里粘贴）、导入朋友发来的（看一眼、确认照片主人同意、导入）。
// 界面只发 PetAction，文件读写、存盘对话框都由 App 做

/// 分享卡片的草稿。CanShareVoice：有能带的人设（口头禅、说话风格、例句）
public sealed record ShareDraft(Guid PetID, string Name, bool CanShareVoice);

/// 导入确认卡片：包里是什么样的一只
public sealed record ImportDraft(Guid Id, string Name, string Summary, string Note, IReadOnlyList<string> Contents,
    ImageSource? Portrait, IReadOnlyList<string> SameNames, string FileName);

/// 窗口底部的一条提示（存好了、导入不了……）。Reveal：「在文件夹中显示」哪个文件
public sealed record Notice(string Text, bool IsError = false, string? Reveal = null)
{
    public Guid Id { get; } = Guid.NewGuid();
}

/// 分享相关的规则（纯函数，可以测试）
public static class ShareRules
{
    /// 存文件时的默认文件名：名字里不能放进文件名的字符换掉（和 Mac 一样，再加上 Windows 不让用的那几个）
    public static string FileName(string name)
    {
        const string bad = "/:\\?%*|\"<>";
        var sb = new System.Text.StringBuilder();
        foreach (var r in name.EnumerateRunes())
            sb.Append((r.IsBmp && bad.Contains((char)r.Value)) || System.Text.Rune.IsControl(r) ? "-" : r.ToString());
        var s = sb.ToString().Trim();
        while (s.StartsWith('.')) s = s[1..];
        s = s.TrimEnd('.', ' ');                           // Windows 不让文件名以点、空格结尾
        if (s.Length == 0 || IsReserved(s)) s = Text.One("share.fileName.fallback");
        return s + "." + PetPack.FileExtension;
    }

    /// Windows 保留的名字（CON、NUL、COM1……）当不了文件名
    static bool IsReserved(string s)
    {
        var u = s.ToUpperInvariant();
        return u is "CON" or "PRN" or "AUX" or "NUL" || (u.Length == 4 && (u.StartsWith("COM") || u.StartsWith("LPT")) && char.IsAsciiDigit(u[3]));
    }

    /// 是不是桌宠包（按扩展名，拖进来的、选的文件先过一遍）
    public static bool IsPackFile(string path)
    {
        var ext = System.IO.Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        return ext == PetPack.FileExtension || ext == PetPack.OldFileExtension;
    }

}

/// 两张卡片、提示条、拖进来时的提示（PetsPage 叠在内容上面）
public static class ShareCards
{
    /// 浮在「我的桌宠」上面的一张卡片：背后压暗，点暗处不关（免得误触丢了写好的留言）
    static FrameworkElement Overlay(UIElement content)
    {
        var g = new Grid { Background = new SolidColorBrush(Color.FromArgb((byte)(DP.Dark ? 115 : 72), 0, 0, 0)) };
        var card = new Border
        {
            Width = 460,
            Padding = new Thickness(DP.Space.XL),
            Background = DP.B(DP.Canvas),
            BorderBrush = DP.B(DP.Hairline),
            BorderThickness = new Thickness(0.5),
            CornerRadius = new CornerRadius(DP.Radius.XL),
            Effect = UI.CardShadow(3),
            Child = content,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(DP.Space.L),
        };
        g.Children.Add(card);
        g.MouseDown += (_, e) => e.Handled = true;
        return g;
    }

    /// 一行小字说明（前面一个图标）
    static FrameworkElement Hint(string symbol, string text, DPColor tint)
    {
        var d = new DockPanel();
        var ic = UI.Icon(symbol, 11, tint);
        ic.Margin = new Thickness(0, 2, 6, 0);
        ic.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(ic, Dock.Left);
        d.Children.Add(ic);
        d.Children.Add(UI.Label(text, DP.Caption, tint, wrap: true, maxLines: 4));
        return d;
    }

    /// 卡片左上角的小舞台：站在地上的头像（全身照等 W2 画法做好再换）
    static FrameworkElement MiniStage(ImageSource? head)
    {
        var g = new Grid { Width = 120, Height = 132 };
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(DP.Radius.M), Background = DP.B(DP.Surface),
            BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
        });
        g.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(DP.Radius.M),
            Background = new LinearGradientBrush(DP.C(DP.Amber.Opacity(0)), DP.C(DP.Amber.Opacity(0.14)), 90),
        });
        g.Children.Add(new Ellipse
        {
            Width = 64, Height = 8, Fill = DP.B(DP.Ink.Opacity(0.10)), VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 12), Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 4 },
        });
        var av = UI.Avatar(head, 72);
        av.VerticalAlignment = VerticalAlignment.Bottom;
        av.Margin = new Thickness(0, 0, 0, 18);
        g.Children.Add(av);
        return g;
    }

    static StackPanel Column(double gap, params UIElement[] items)
    {
        var sp = new StackPanel();
        foreach (var i in items)
        {
            if (sp.Children.Count > 0 && i is FrameworkElement fe) fe.Margin = new Thickness(fe.Margin.Left, gap, fe.Margin.Right, fe.Margin.Bottom);
            sp.Children.Add(i);
        }
        return sp;
    }

    /// 输入框（和设置页的日历链接框一样的样子）
    public static TextBox Field(string text, string a11y)
    {
        var box = new TextBox
        {
            Text = text,
            FontFamily = DP.BodyText.Family, FontSize = DP.BodyText.Size,
            Foreground = DP.B(DP.Ink), Background = DP.B(DP.Raised), CaretBrush = DP.B(DP.Ink),
            BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5),
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        box.GotKeyboardFocus += (_, _) => { box.BorderBrush = DP.B(DP.Accent); box.BorderThickness = new Thickness(1.5); };
        box.LostKeyboardFocus += (_, _) => { box.BorderBrush = DP.B(DP.Hairline); box.BorderThickness = new Thickness(1); };
        AutomationProperties.SetName(box, a11y);
        return box;
    }

    /// 分享一只：留一句话、带不带人设，存成文件，或者复制文件去聊天窗口粘贴。
    /// state：留言、带不带人设（整个窗口重搭时留着）
    public static FrameworkElement Share(PetsModel m, ShareDraft d, ImageSource? head, ShareState state)
    {
        var top = new DockPanel();
        var stage = MiniStage(head);
        stage.Margin = new Thickness(0, 0, DP.Space.L, 0);
        DockPanel.SetDock(stage, Dock.Left);
        top.Children.Add(stage);
        top.Children.Add(Column(6,
            UI.Label(Text.One("share.title", ("名字", d.Name)), DP.Title, DP.Ink, wrap: true, maxLines: 2),
            UI.Label(Text.One("share.detail"), DP.Callout, DP.Ink2, wrap: true, maxLines: 5)));

        var noteHead = new DockPanel();
        var count = UI.Label($"{state.Note.Length}/{PetPack.MaxNote}", DP.Caption, DP.Ink3);
        DockPanel.SetDock(count, Dock.Right);
        noteHead.Children.Add(count);
        noteHead.Children.Add(UI.Label(Text.One("share.note"), DP.Caption, DP.Ink3));
        var box = Field(state.Note, Text.One("share.note"));
        box.MaxLength = PetPack.MaxNote;
        var placeholder = UI.Label(Text.One("share.note.placeholder"), DP.BodyText, DP.Ink3);
        placeholder.IsHitTestVisible = false;
        placeholder.Margin = new Thickness(11, 0, 0, 0);
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        placeholder.Visibility = state.Note.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) =>
        {
            state.Note = box.Text;
            count.Text = $"{box.Text.Length}/{PetPack.MaxNote}";
            placeholder.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        var field = new Grid();
        field.Children.Add(box);
        field.Children.Add(placeholder);
        state.Focus = box;

        var persona = new DockPanel();
        var tg = UI.Toggle(Text.One("share.persona"), state.WithPersona && d.CanShareVoice, on => state.WithPersona = on);
        tg.IsEnabled = d.CanShareVoice;
        tg.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(tg, Dock.Right);
        persona.Children.Add(tg);
        var pText = Column(2,
            UI.Label(Text.One("share.persona"), DP.Headline, d.CanShareVoice ? DP.Ink : DP.Ink3),
            UI.Label(Text.One(d.CanShareVoice ? "share.persona.detail" : "share.persona.none"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3));
        pText.Margin = new Thickness(0, 0, 10, 0);
        persona.Children.Add(pText);

        var hints = Column(5,
            Hint("person.crop.circle.badge.questionmark", Text.One("share.hint.consent"), DP.AccentText),
            Hint("lock", Text.One("share.hint.notIncluded"), DP.Ink3));

        bool Persona() => state.WithPersona && d.CanShareVoice;
        var buttons = new DockPanel { LastChildFill = false };
        var cancel = UI.Button(Text.One("share.cancel"), ButtonKind.Ghost, click: m.CancelShare);
        cancel.IsCancel = true;
        DockPanel.SetDock(cancel, Dock.Left);
        buttons.Children.Add(cancel);
        var save = UI.Button(Text.One("share.save"), ButtonKind.Primary, click: () => m.Perform(new PetAction.SavePack(d.PetID, state.Note, Persona())));
        save.IsDefault = true;
        DockPanel.SetDock(save, Dock.Right);
        var send = UI.Button(Text.One("share.send"), ButtonKind.Secondary, click: () => m.Perform(new PetAction.CopyPack(d.PetID, state.Note, Persona())), symbol: "doc.on.doc");
        send.ToolTip = Text.One("share.send.help");
        send.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(send, Dock.Right);
        buttons.Children.Add(save);
        buttons.Children.Add(send);

        var col = Column(DP.Space.L, top, Column(6, noteHead, field), persona, hints, buttons);
        AutomationProperties.SetName(col, Text.One("share.title", ("名字", d.Name)));
        return Overlay(col);
    }

    /// 朋友发来的一只：看一眼、确认照片主人同意，才能导入。state：勾没勾「同意」
    public static FrameworkElement Import(PetsModel m, ImportDraft d, ShareState state)
    {
        var title = UI.Label(d.SameNames.Count == 0 ? Text.One("share.import.title") : Text.One("share.import.title.again", ("名字", d.Name)),
            DP.Title, DP.Ink, wrap: true, maxLines: 2);

        var info = new StackPanel();
        info.Children.Add(UI.Label(d.Name, DP.Name, DP.Ink));
        var sum = UI.Label(d.Summary, DP.Callout, DP.Ink2, wrap: true, maxLines: 2);
        sum.Margin = new Thickness(0, 6, 0, 0);
        info.Children.Add(sum);
        if (d.Note.Length > 0)
        {
            var note = new Border
            {
                Background = DP.B(DP.AccentSoft), CornerRadius = new CornerRadius(DP.Radius.S),
                Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                Child = UI.Label(Text.One("share.import.note", ("留言", d.Note)), DP.BodyText, DP.Ink, wrap: true, maxLines: 3),
            };
            AutomationProperties.SetName(note, Text.One("share.import.note.a11y", ("留言", d.Note)));
            info.Children.Add(note);
        }
        var cont = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        cont.Children.Add(UI.Label(Text.One("share.import.contents"), DP.Caption, DP.Ink3));
        foreach (var c in d.Contents)
        {
            var h = Hint("checkmark", c, DP.Ink2);
            h.Margin = new Thickness(0, 3, 0, 0);
            cont.Children.Add(h);
        }
        info.Children.Add(cont);
        var top = new DockPanel();
        var stage = MiniStage(d.Portrait);
        stage.Margin = new Thickness(0, 0, DP.Space.L, 0);
        stage.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(stage, Dock.Left);
        top.Children.Add(stage);
        top.Children.Add(info);

        var items = new List<UIElement> { title, top };
        if (d.SameNames.Count > 0)
        {
            string names = string.Join(Text.One("share.import.duplicate.separator"), d.SameNames.Select(n => Text.One("share.import.duplicate.name", ("名字", n))));
            items.Add(Hint("exclamationmark.circle", Text.One("share.import.duplicate", ("名字列表", names)), DP.Brick));
        }

        Button? ok = null;
        var cbText = Column(2,
            UI.Label(Text.One("share.import.consent"), DP.BodyText, DP.Ink, wrap: true, maxLines: 2),
            UI.Label(Text.One("share.import.consent.detail"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3));
        var cb = new CheckBox { IsChecked = state.Agreed, Content = cbText, Cursor = Cursors.Hand, VerticalContentAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(cb, Text.One("share.import.consent"));
        cb.Click += (_, _) => { state.Agreed = cb.IsChecked == true; if (ok != null) ok.IsEnabled = state.Agreed; };
        items.Add(cb);

        var buttons = new DockPanel { LastChildFill = false };
        var cancel = UI.Button(Text.One("share.cancel"), ButtonKind.Ghost, click: m.CancelImport);
        cancel.IsCancel = true;
        DockPanel.SetDock(cancel, Dock.Left);
        buttons.Children.Add(cancel);
        ok = UI.Button(Text.One(d.SameNames.Count == 0 ? "share.import.confirm" : "share.import.confirm.again"), ButtonKind.Primary,
            click: () => m.Perform(new PetAction.ConfirmImport(d.Id, state.Agreed)));
        ok.IsEnabled = state.Agreed;
        ok.IsDefault = true;
        DockPanel.SetDock(ok, Dock.Right);
        buttons.Children.Add(ok);
        items.Add(buttons);
        return Overlay(Column(DP.Space.L, [.. items]));
    }

    /// 窗口底部的提示（几秒后自己消失由 PetsPage 管）
    public static FrameworkElement NoticeBar(PetsModel m, Notice n)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var ic = UI.Icon(n.IsError ? "exclamationmark.triangle.fill" : "checkmark.circle.fill", 14, n.IsError ? DP.Brick : DP.Sage);
        ic.VerticalAlignment = VerticalAlignment.Center;
        ic.Margin = new Thickness(0, 0, 10, 0);
        row.Children.Add(ic);
        var t = UI.Label(n.Text, DP.Callout, DP.Ink, wrap: true, maxLines: 2);
        t.MaxWidth = 420;
        t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        if (n.Reveal is { } path)
        {
            var r = UI.Button(Text.One("share.notice.reveal"), ButtonKind.Ghost, ButtonSize.Small, () => m.Perform(new PetAction.RevealFile(path)));
            r.Margin = new Thickness(8, 0, 0, 0);
            r.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(r);
        }
        var x = UI.IconButton("xmark", Text.One("share.notice.close"), 22, () => m.SetNotice(null));
        x.Margin = new Thickness(8, 0, 0, 0);
        x.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(x);
        var bar = UI.GlassPanel(row, 0, false);
        bar.Padding = new Thickness(14, 8, 8, 8);
        bar.CornerRadius = new CornerRadius(DP.Radius.L);
        bar.Effect = UI.CardShadow(2);
        bar.HorizontalAlignment = HorizontalAlignment.Center;
        bar.VerticalAlignment = VerticalAlignment.Bottom;
        bar.Margin = new Thickness(0, 0, 0, 18);
        AutomationProperties.SetLiveSetting(bar, AutomationLiveSetting.Polite);
        return bar;
    }

    /// 拖着桌宠包进窗口时盖上的一层
    public static FrameworkElement DropHint()
    {
        var g = new Grid { Background = DP.B(DP.Canvas.Opacity(0.85)), IsHitTestVisible = false };
        g.Children.Add(new Rectangle
        {
            Stroke = DP.B(DP.Accent), StrokeThickness = 2, StrokeDashArray = [4, 3], RadiusX = DP.Radius.XL, RadiusY = DP.Radius.XL,
            Margin = new Thickness(12),
        });
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var ic = UI.Icon("tray.and.arrow.down", 34, DP.AccentText);
        ic.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(ic);
        var t = UI.Label(Text.One("share.drop.title"), DP.Title, DP.Ink);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 10, 0, 0);
        sp.Children.Add(t);
        var dd = UI.Label(Text.One("share.drop.detail"), DP.Callout, DP.Ink3);
        dd.HorizontalAlignment = HorizontalAlignment.Center;
        dd.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(dd);
        g.Children.Add(sp);
        return g;
    }
}

/// 卡片上正在填的东西（窗口重搭时留着）
public sealed class ShareState
{
    public string Note = "";
    public bool WithPersona = true;
    public bool Agreed;
    /// 打开分享卡片时把光标放进留言框
    public TextBox? Focus;
}
