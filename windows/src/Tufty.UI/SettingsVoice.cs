using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

// 设置页「会说话」一块（和 Mac 版 VoiceSettings.swift 一样）：开关、用谁的模型、Claude 的 Key 和档位、
// 每天上限和花费、带不带具体内容、事件台词本、试一试、看看会发什么、聊天记录
public sealed partial class SettingsPage
{
    /// 正在填的 Key（整页重搭时留着；存了就清空）
    string keyDraft = "";
    bool keyDraftFocused;
    /// 正在问「清空全部聊天记录？」
    bool confirmingClear;

    FrameworkElement Voice()
    {
        var v = m.State.Voice;
        var rows = new List<UIElement>
        {
            ToggleRow(Text.One("talk.on.title"), Text.One(v.On ? "talk.on.detailOn" : "talk.on.detailOff"), "text.bubble.fill",
                v.On, on => m.Send(new SettingsAction.SetVoiceOn(on)), DP.Rose),
        };
        if (v.On)
        {
            rows.Add(Div());
            rows.Add(UI.SettingRow(Text.One("talk.engine.title"),
                Text.One(v.Engine == VoiceEngineKind.Apple ? "talk.engine.apple.detail" : "talk.engine.claude.detail"),
                v.Engine == VoiceEngineKind.Apple ? "cpu" : "sparkle",
                Segmented(Enum.GetValues<VoiceEngineKind>(), v.Engine, e => e.Title(), e => m.Send(new SettingsAction.SetVoiceEngine(e)),
                    Text.One("talk.engine.title")), DP.AccentText));
            rows.Add(Indent(v.Engine == VoiceEngineKind.Apple ? LocalStatus(v) : ClaudeOptions(v)));
            rows.Add(Div());
            rows.Add(ToggleRow(Text.One("talk.share.title"), Text.One(v.ShareDetails ? "talk.share.detailOn" : "talk.share.detailOff"),
                "doc.text.magnifyingglass", v.ShareDetails, on => m.Send(new SettingsAction.SetVoiceShare(on)), DP.Amber));
            rows.Add(Div());
            rows.Add(BookRows(v));
            rows.Add(Div());
            rows.Add(TryRows(v));
            rows.Add(Div());
            rows.Add(ChatHistoryRow(v));
            if (v.Fake)
            {
                var note = new StackPanel { Orientation = Orientation.Horizontal };
                var ic = UI.Icon("testtube.2", 11, DP.Ink3);
                ic.Margin = new Thickness(0, 1, 6, 0);
                ic.VerticalAlignment = VerticalAlignment.Center;
                note.Children.Add(ic);
                note.Children.Add(UI.Label(Text.One("talk.fakeNote"), DP.Caption, DP.Ink3));
                rows.Add(Indent(note));
            }
        }
        else if (v.ChatCount > 0)
        {
            rows.Add(Div());
            rows.Add(ChatHistoryRow(v));
        }
        return Section(Text.One("talk.title"), Text.One("talk.detail"), [.. rows]);
    }

    /// 本机模型能不能用
    static FrameworkElement LocalStatus(VoiceInfo v)
    {
        var dock = new DockPanel();
        var ic = UI.Icon(v.LocalOK ? "checkmark.circle.fill" : "exclamationmark.circle", 13, v.LocalOK ? DP.Sage : DP.Amber);
        ic.Margin = new Thickness(0, 1, DP.Space.S, 0);
        ic.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(ic, Dock.Left);
        dock.Children.Add(ic);
        dock.Children.Add(UI.Label(v.LocalWhy, DP.Callout, DP.Ink2, wrap: true, maxLines: 5));
        return dock;
    }

    /// Claude：Key、用哪一档、每天上限和花费
    FrameworkElement ClaudeOptions(VoiceInfo v)
    {
        var sp = new StackPanel();
        sp.Children.Add(KeyRows(v));
        var tier = UI.Label(Text.One("talk.claude.tier"), DP.Caption, DP.Ink3);
        tier.Margin = new Thickness(0, DP.Space.M, 0, 6);
        sp.Children.Add(tier);
        foreach (var model in Enum.GetValues<ClaudeModel>()) sp.Children.Add(ModelChoice(model, v.Model == model));
        var spend = Spend(v);
        spend.Margin = new Thickness(0, DP.Space.M, 0, 0);
        sp.Children.Add(spend);
        return sp;
    }

    FrameworkElement KeyRows(VoiceInfo v)
    {
        var sp = new StackPanel();
        if (v.KeyMasked is { } masked)
        {
            var dock = new DockPanel();
            var del = UI.Button(Text.One("talk.claude.key.delete"), ButtonKind.Ghost, ButtonSize.Small, () => m.Send(new SettingsAction.DeleteVoiceKey()));
            del.ToolTip = Text.One("talk.claude.key.deleteHelp");
            DockPanel.SetDock(del, Dock.Right);
            dock.Children.Add(del);
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var ic = UI.Icon("key.fill", 12, DP.Sage);
            ic.Margin = new Thickness(0, 1, DP.Space.S, 0);
            ic.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(ic);
            line.Children.Add(UI.Label(Text.One("talk.claude.key.saved"), DP.BodyText, DP.Ink));
            var mono = UI.Label(masked, new TextStyle(new FontFamily("Cascadia Mono, Consolas"), 12.5, FontWeights.Normal), DP.Ink2);
            mono.Margin = new Thickness(DP.Space.S, 0, 0, 0);
            mono.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(mono);
            dock.Children.Add(line);
            sp.Children.Add(dock);
            var note = UI.Label(Text.One("talk.claude.key.savedNote"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3);
            note.Margin = new Thickness(0, 4, 0, 0);
            sp.Children.Add(note);
        }
        else
        {
            sp.Children.Add(UI.Label("API Key", DP.Caption, DP.Ink3));
            var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0), MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left };
            var box = new PasswordBox
            {
                Password = keyDraft, MinWidth = 260,
                FontFamily = DP.BodyText.Family, FontSize = DP.BodyText.Size,
                Foreground = DP.B(DP.Ink), Background = DP.B(DP.Raised), CaretBrush = DP.B(DP.Ink),
                BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(box, "Claude API Key");
            var placeholder = UI.Label(Text.One("talk.claude.key.placeholder"), DP.BodyText, DP.Ink3);
            placeholder.IsHitTestVisible = false;
            placeholder.Margin = new Thickness(11, 0, 0, 0);
            placeholder.VerticalAlignment = VerticalAlignment.Center;
            placeholder.Visibility = keyDraft.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var save = UI.Button(Text.One("talk.claude.key.save"), ButtonKind.Secondary, ButtonSize.Small);
            save.IsEnabled = keyDraft.Trim().Length > 0;
            void Submit()
            {
                var k = box.Password;
                if (k.Trim().Length == 0) return;
                keyDraft = "";
                box.Clear();
                m.Send(new SettingsAction.SaveVoiceKey(k));
            }
            save.Click += (_, _) => Submit();
            box.PasswordChanged += (_, _) =>
            {
                keyDraft = box.Password;
                placeholder.Visibility = keyDraft.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                save.IsEnabled = keyDraft.Trim().Length > 0;
            };
            box.GotKeyboardFocus += (_, _) => { keyDraftFocused = true; box.BorderBrush = DP.B(DP.Accent); };
            box.LostKeyboardFocus += (_, _) => { keyDraftFocused = false; box.BorderBrush = DP.B(DP.Hairline); };
            box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Submit(); e.Handled = true; } };
            if (keyDraftFocused) box.Loaded += (_, _) => box.Focus();
            save.Margin = new Thickness(DP.Space.S, 0, 0, 0);
            save.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(save, Dock.Right);
            row.Children.Add(save);
            var g = new Grid();
            g.Children.Add(box);
            g.Children.Add(placeholder);
            row.Children.Add(g);
            sp.Children.Add(row);
            var hint = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var h = UI.Label(Text.One("talk.claude.key.missingHint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 3);
            h.VerticalAlignment = VerticalAlignment.Center;
            h.MaxWidth = 400;
            hint.Children.Add(h);
            var console = UI.Button(Text.One("talk.claude.key.openConsole"), ButtonKind.Ghost, ButtonSize.Small, () => m.Send(new SettingsAction.OpenClaudeConsole()));
            console.Margin = new Thickness(2, 0, 0, 0);
            hint.Children.Add(console);
            sp.Children.Add(hint);
        }
        if (v.KeyNote is { } kn)
        {
            var w = Warning(kn);
            w.Margin = new Thickness(0, 6, 0, 0);
            sp.Children.Add(w);
        }
        return sp;
    }

    /// 一档模型：单选圆点 + 名字 + 一句话 + 每句大概多少钱
    FrameworkElement ModelChoice(ClaudeModel model, bool selected)
    {
        var dock = new DockPanel { Height = 28 };
        var price = UI.Label(Text.One("talk.claude.model.perChat", ("价钱", PerChat(model))), DP.Number, DP.Ink2);
        price.VerticalAlignment = VerticalAlignment.Center;
        price.Margin = new Thickness(DP.Space.S, 0, 0, 0);
        DockPanel.SetDock(price, Dock.Right);
        dock.Children.Add(price);
        var radio = new Grid { Width = 13, Height = 13, Margin = new Thickness(0, 0, DP.Space.S, 0), VerticalAlignment = VerticalAlignment.Center };
        radio.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = DP.B(selected ? DP.Accent : DP.Ink3), StrokeThickness = 1.3 });
        if (selected) radio.Children.Add(new System.Windows.Shapes.Ellipse { Fill = DP.B(DP.Accent), Margin = new Thickness(3) });
        DockPanel.SetDock(radio, Dock.Left);
        dock.Children.Add(radio);
        var texts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(UI.Label(model.Title(), Fonts.Body(13, selected ? FontWeights.SemiBold : FontWeights.Normal), DP.Ink));
        var blurb = UI.Label(model == ClaudeModel.Opus ? Text.One("talk.claude.model.defaultBlurb", ("说明", model.Blurb())) : model.Blurb(), DP.Callout, DP.Ink3);
        blurb.Margin = new Thickness(DP.Space.S, 0, 0, 0);
        blurb.VerticalAlignment = VerticalAlignment.Center;
        texts.Children.Add(blurb);
        dock.Children.Add(texts);
        var cell = new Border
        {
            Child = dock, Padding = new Thickness(8, 0, 8, 0), MaxWidth = 440, HorizontalAlignment = HorizontalAlignment.Left,
            CornerRadius = new CornerRadius(DP.Radius.S), Background = selected ? DP.B(DP.AccentSoft) : Brushes.Transparent,
        };
        var b = new Button { Content = cell, Template = Plain(), Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left };
        if (!selected)
        {
            b.MouseEnter += (_, _) => cell.Background = DP.B(DP.Ink.Opacity(0.04));
            b.MouseLeave += (_, _) => cell.Background = Brushes.Transparent;
        }
        b.Click += (_, _) => { if (!selected) m.Send(new SettingsAction.SetVoiceModel(model)); };
        AutomationProperties.SetName(b, Text.One("talk.claude.model.a11y", ("名字", model.Title()), ("说明", model.Blurb()), ("价钱", PerChat(model))));
        if (selected) AutomationProperties.SetItemStatus(b, Text.One("win.ui.selected"));
        return b;
    }

    /// 聊一句大概多少钱：人设 + 最近的聊天约 2000 token 进去，回答 + 思考约 300 token 出来
    public static string PerChat(ClaudeModel model) =>
        Text.One("talk.claude.model.about", ("价钱", Usd(model.Price().Cost(new VoiceUsage(2000, 300)))));

    /// 写一本台词本大概多少钱：人设 + 请求约 1500 token 进去，台词 + 思考约 2000 token 出来
    public static string PerBook(ClaudeModel model) => Usd(model.Price().Cost(new VoiceUsage(1500, 2000)));

    static string Usd(double c) => "$" + c.ToString(c >= 0.001 ? "0.000" : "0.0000", System.Globalization.CultureInfo.InvariantCulture);

    /// 「$1（约 7 元）」「不设上限」
    public static string CapTitle(double? cap)
    {
        if (cap is not { } c) return Text.One("talk.claude.cap.none");
        var usd = c == Math.Round(c) ? $"${c:0}" : "$" + c.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        return Text.One("talk.claude.cap.option", ("美元", usd), ("人民币", $"{(int)Math.Round(c * 7)}"));
    }

    FrameworkElement Spend(VoiceInfo v)
    {
        var sp = new StackPanel();
        var top = new WrapPanel();
        var label = UI.Label(Text.One("talk.claude.cap.label"), DP.BodyText, DP.Ink2);
        label.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(label);
        var pick = UI.Button(CapTitle(v.DailyCap), ButtonKind.Secondary, ButtonSize.Small, null, "chevron.down", symbolAfter: true);
        pick.Margin = new Thickness(DP.Space.S, 0, DP.Space.S, 0);
        var menu = new ContextMenu();
        foreach (var c in VoiceSettings.CapChoices)
        {
            var i = new MenuItem { Header = CapTitle(c), IsCheckable = true, IsChecked = c == v.DailyCap };
            i.Click += (_, _) => { if (c != m.State.Voice.DailyCap) m.Send(new SettingsAction.SetVoiceCap(c)); };
            menu.Items.Add(i);
        }
        pick.ContextMenu = menu;
        pick.Click += (_, _) => { menu.PlacementTarget = pick; menu.Placement = PlacementMode.Bottom; menu.IsOpen = true; };
        AutomationProperties.SetName(pick, Text.One("talk.claude.cap.label"));
        top.Children.Add(pick);
        var hint = UI.Label(Text.One("talk.claude.cap.hint"), DP.Caption, DP.Ink3);
        hint.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(hint);
        sp.Children.Add(top);
        var spent = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var ic = UI.Icon("chart.bar.fill", 11, v.OverCap ? DP.Brick : DP.Ink3);
        ic.Margin = new Thickness(0, 1, 6, 0);
        ic.VerticalAlignment = VerticalAlignment.Center;
        spent.Children.Add(ic);
        spent.Children.Add(UI.Label(Text.One("talk.claude.cap.spent", ("今天花的", v.SpentToday), ("次数", $"{v.RequestsToday}"), ("这个月花的", v.SpentMonth)), DP.Number, DP.Ink2));
        if (v.OverCap)
        {
            var over = UI.Label(Text.One("talk.claude.cap.over"), DP.Caption, DP.Brick);
            over.Margin = new Thickness(6, 0, 0, 0);
            over.VerticalAlignment = VerticalAlignment.Center;
            spent.Children.Add(over);
        }
        sp.Children.Add(spent);
        var est = UI.Label(Text.One("talk.claude.cap.estimate"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2);
        est.Margin = new Thickness(0, 4, 0, 0);
        sp.Children.Add(est);
        return sp;
    }

    /// 事件台词本：每只一本，写好了几句、什么时候写的、给你看几句；「现在重写」
    FrameworkElement BookRows(VoiceInfo v)
    {
        var sp = new StackPanel();
        var detail = Text.One("talk.books.detail")
            + (v.Engine == VoiceEngineKind.Claude && !v.Fake ? Text.One("talk.books.claudeCost", ("价钱", PerBook(v.Model))) : "");
        var rewrite = UI.Button(Text.One("talk.books.rewrite"), ButtonKind.Secondary, ButtonSize.Small, () => m.Send(new SettingsAction.RewriteBooks()));
        rewrite.IsEnabled = !v.Books.Any(b => b.Writing);
        rewrite.ToolTip = Text.One("talk.books.rewriteHelp");
        sp.Children.Add(UI.SettingRow(Text.One("talk.books.title"), detail, "book.closed.fill", rewrite, DP.Amber));
        foreach (var b in v.Books) sp.Children.Add(BookLine(b));
        return sp;
    }

    static FrameworkElement BookLine(BookInfo b)
    {
        var sp = new StackPanel { Margin = new Thickness(40, DP.Space.XS, 0, DP.Space.XS) };
        var head = new WrapPanel();
        var name = UI.Label(b.Name, Fonts.Body(13, FontWeights.SemiBold), DP.Ink);
        name.Margin = new Thickness(0, 0, 6, 0);
        head.Children.Add(name);
        if (b.Writing)
        {
            var w = UI.Label(Text.One("talk.books.writing"), DP.Callout, DP.Ink2);
            w.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(w);
        }
        else
        {
            if (b.Failed is { } why)
            {
                var ic = UI.Icon("exclamationmark.circle", 11, DP.Brick);
                ic.Margin = new Thickness(0, 1, 4, 0);
                ic.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(ic);
                var f = UI.Label(Text.One("talk.books.failed", ("原因", why)), DP.Callout, DP.Brick, wrap: true, maxLines: 2);
                f.Margin = new Thickness(0, 0, 6, 0);
                f.VerticalAlignment = VerticalAlignment.Center;
                head.Children.Add(f);
            }
            var status = UI.Label(b.Status, DP.Callout, DP.Ink3);
            status.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(status);
        }
        sp.Children.Add(head);
        if (b.Sample.Count > 0)
        {
            var s = new TextBox
            {
                Text = string.Join(" ", b.Sample.Select(x => Text.One("talk.books.sampleLine", ("台词", x)))),
                IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
                TextWrapping = TextWrapping.Wrap, MaxLines = 2, Foreground = DP.B(DP.Ink2),
                FontFamily = DP.Caption.Family, FontSize = DP.Caption.Size, FontWeight = DP.Caption.Weight,
                Margin = new Thickness(-2, 3, 0, 0),
            };
            sp.Children.Add(s);
        }
        return sp;
    }

    /// 试一试 + 看看会发什么
    FrameworkElement TryRows(VoiceInfo v)
    {
        var sp = new StackPanel();
        bool claude = v.Engine == VoiceEngineKind.Claude;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var preview = UI.Button(Text.One(v.Preview == null ? "talk.try.preview" : "talk.try.collapse"), ButtonKind.Ghost, ButtonSize.Small,
            () => m.Send(new SettingsAction.ToggleVoicePreview()));
        preview.ToolTip = Text.One("talk.try.previewHelp");
        buttons.Children.Add(preview);
        var go = UI.Button(Text.One("talk.try.button"), ButtonKind.Primary, ButtonSize.Small, () => m.Send(new SettingsAction.TryVoice()));
        go.IsEnabled = !v.Trying;
        go.Margin = new Thickness(DP.Space.S, 0, 0, 0);
        buttons.Children.Add(go);
        sp.Children.Add(UI.SettingRow(Text.One("talk.try.title"),
            Text.One("talk.try.detail") + (claude && !v.Fake ? Text.One("talk.try.cost", ("模型", v.Model.Title()), ("价钱", PerChat(v.Model))) : ""),
            "play.circle.fill", buttons, DP.Sage));
        if (v.Trying)
        {
            var w = UI.Label(Text.One("talk.try.waiting"), DP.Callout, DP.Ink2);
            sp.Children.Add(Indent(w));
        }
        else if (v.TryResult is { } r)
        {
            var dock = new DockPanel();
            var ic = UI.Icon(r.Ok ? "checkmark.circle.fill" : "xmark.circle.fill", 13, r.Ok ? DP.Sage : DP.Brick);
            ic.Margin = new Thickness(0, 2, 6, 0);
            ic.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(ic, Dock.Left);
            dock.Children.Add(ic);
            var col = new StackPanel();
            col.Children.Add(Selectable(r.Text, DP.BodyText, DP.Ink));
            if (r.Detail.Length > 0)
            {
                var d = UI.Label(r.Detail, DP.Caption, DP.Ink3, wrap: true, maxLines: 4);
                d.Margin = new Thickness(0, 2, 0, 0);
                col.Children.Add(d);
            }
            dock.Children.Add(col);
            sp.Children.Add(Indent(dock));
        }
        if (v.Preview is { } p)
        {
            var col = new StackPanel();
            col.Children.Add(UI.Label(Text.One("talk.try.previewNote"), DP.Caption, DP.Ink3, wrap: true, maxLines: 2));
            var text = new TextBox
            {
                Text = p, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 11, Foreground = DP.B(DP.Ink2), Padding = new Thickness(10),
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            };
            AutomationProperties.SetName(text, Text.One("talk.try.preview"));
            var box = new Border
            {
                Child = text, Height = 220, Margin = new Thickness(0, 4, 0, 0),
                CornerRadius = new CornerRadius(DP.Radius.S), Background = DP.B(DP.Raised), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
            };
            col.Children.Add(box);
            sp.Children.Add(Indent(col));
        }
        return sp;
    }

    /// 能选中复制的一段字（「试一试」的回答）
    static TextBox Selectable(string text, TextStyle style, DPColor color) => new()
    {
        Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0),
        Margin = new Thickness(-2, 0, 0, 0), TextWrapping = TextWrapping.Wrap,
        FontFamily = style.Family, FontSize = style.Size, FontWeight = style.Weight, Foreground = DP.B(color),
    };

    /// 聊天记录：一共几句、清空（先问一下）
    FrameworkElement ChatHistoryRow(VoiceInfo v)
    {
        int n = v.ChatCount;
        var detail = n == 0 ? Text.One("talk.history.detailEmpty", ("上限", $"{VoicePrompt.HistoryLimit}"))
                            : Text.One("talk.history.detail", ("个数", $"{n}"), ("上限", $"{VoicePrompt.HistoryLimit}"));
        var clear = UI.Button(Text.One("talk.history.clear"), ButtonKind.Ghost, ButtonSize.Small, () => { confirmingClear = true; Rebuild(); });
        clear.IsEnabled = n > 0 && !confirmingClear;
        var sp = new StackPanel();
        sp.Children.Add(UI.SettingRow(Text.One("talk.history.title"), detail, "text.bubble", clear, DP.Ink2));
        if (confirmingClear && n > 0)
        {
            var card = new StackPanel();
            card.Children.Add(UI.Label(Text.One("talk.history.confirm.title"), DP.Headline, DP.Ink, wrap: true, maxLines: 2));
            var msg = UI.Label(Text.One("talk.history.confirm.message"), DP.Callout, DP.Ink2, wrap: true, maxLines: 3);
            msg.Margin = new Thickness(0, 4, 0, DP.Space.M);
            card.Children.Add(msg);
            var btns = new StackPanel { Orientation = Orientation.Horizontal };
            var yes = UI.Button(Text.One("talk.history.confirm.clear"), ButtonKind.Destructive, ButtonSize.Small, () =>
            {
                confirmingClear = false;
                m.Send(new SettingsAction.ClearChats());
            });
            var no = UI.Button(Text.One("talk.history.confirm.cancel"), ButtonKind.Secondary, ButtonSize.Small, () => { confirmingClear = false; Rebuild(); });
            no.Margin = new Thickness(DP.Space.S, 0, 0, 0);
            btns.Children.Add(yes);
            btns.Children.Add(no);
            card.Children.Add(btns);
            var border = new Border
            {
                Child = card, Padding = new Thickness(DP.Space.M), CornerRadius = new CornerRadius(DP.Radius.M),
                Background = DP.B(DP.Brick.Opacity(0.06)), BorderBrush = DP.B(DP.Brick.Opacity(0.25)), BorderThickness = new Thickness(1),
            };
            AutomationProperties.SetName(border, Text.One("talk.history.confirm.title"));
            sp.Children.Add(Indent(border));
        }
        return sp;
    }

    /// 自测用：点「清空」以后的确认框
    public void AskClearChats() { confirmingClear = true; Rebuild(); }
}
