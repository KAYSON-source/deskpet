using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Tufty.Core;

namespace Tufty.UI;

/// 「我的桌宠」详情里的人设（和 Mac 版 PersonaEditor.swift 一样）：怎么称呼你、口头禅、说话风格、你们的关系、他会说的话。
/// 改完（回车、点别处、离开这页、关窗口）自动保存；称呼和口头禅马上混进它说的话里。
/// 页面每秒刷新：这个编辑框整页重搭时也是同一个（PetsPage 留着它），正在输入时不重搭
public sealed class PersonaEditor
{
    public Guid PetId { get; }
    public FrameworkElement View { get; }
    /// 正在这里输入（页面这时不重搭，免得冲掉输入框）
    public bool IsTyping => View.IsKeyboardFocusWithin;

    readonly Action<PetPersona> save;
    readonly Action tryIt;
    readonly TextBox nickname, style, relationship, examples, newPhrase;
    readonly WrapPanel phrases;
    readonly Grid newPhraseBox;
    readonly TextBlock newPhrasePlaceholder;
    readonly Button tryButton;
    List<string> catchphrases = [];
    /// 上次存的（或者从档案读来的），整理过
    PetPersona saved;

    public PersonaEditor(PetInfo pet, Action<PetPersona> save, Action tryIt)
    {
        PetId = pet.Id;
        this.save = save;
        this.tryIt = tryIt;
        saved = pet.Persona.Cleaned();

        nickname = Single(Text.One("pets.persona.nickname"), PetPersona.MaxNickname);
        relationship = Single(Text.One("pets.persona.relationship"), PetPersona.MaxRelationship);
        style = Multi(Text.One("pets.persona.style"), PetPersona.MaxStyle);
        examples = Multi(Text.One("pets.persona.examples"), null);

        // 口头禅：一个个小标签，点 × 删掉；最后一个输入框回车加一句
        phrases = new WrapPanel();
        newPhrase = new TextBox
        {
            FontFamily = DP.Callout.Family, FontSize = DP.Callout.Size,
            Foreground = DP.B(DP.Ink), Background = System.Windows.Media.Brushes.Transparent, CaretBrush = DP.B(DP.Ink),
            BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, MinWidth = 150,
        };
        AutomationProperties.SetName(newPhrase, Text.One("pets.persona.catchphrases"));
        Clip(newPhrase, PetPersona.MaxCatchphrase);
        newPhrasePlaceholder = UI.Label("", DP.Callout, DP.Ink3);
        newPhrasePlaceholder.IsHitTestVisible = false;
        newPhrasePlaceholder.VerticalAlignment = VerticalAlignment.Center;
        newPhrase.TextChanged += (_, _) => newPhrasePlaceholder.Visibility = newPhrase.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var inner = new Grid();
        inner.Children.Add(newPhrasePlaceholder);
        inner.Children.Add(newPhrase);
        var pill = new Border
        {
            Child = inner, MinWidth = 166, MaxWidth = 320, Height = 24, Padding = new Thickness(8, 0, 8, 0),
            CornerRadius = new CornerRadius(12), Background = DP.B(DP.Raised),
            BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
        };
        newPhrase.GotKeyboardFocus += (_, _) => { pill.BorderBrush = DP.B(DP.Accent); pill.BorderThickness = new Thickness(1.5); };
        newPhrase.LostKeyboardFocus += (_, _) => { pill.BorderBrush = DP.B(DP.Hairline); pill.BorderThickness = new Thickness(0.5); Commit(); };
        newPhrase.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            TakePendingPhrase();
            Commit();
            newPhrase.Focus();      // 接着加下一句
        };
        newPhraseBox = new Grid { Margin = new Thickness(0, 0, 6, 6) };
        newPhraseBox.Children.Add(pill);

        tryButton = UI.Button(Text.One("pets.persona.try"), ButtonKind.Secondary, ButtonSize.Small, () => { Commit(); tryIt(); }, "text.bubble");
        ToolTipService.SetShowOnDisabled(tryButton, true);
        tryButton.VerticalAlignment = VerticalAlignment.Top;
        var hint = UI.Label(Text.One("pets.persona.hint"), DP.Caption, DP.Ink3, wrap: true, maxLines: 4);
        hint.Margin = new Thickness(10, 0, 0, 0);
        hint.VerticalAlignment = VerticalAlignment.Center;
        var bottom = new DockPanel();
        DockPanel.SetDock(tryButton, Dock.Left);
        bottom.Children.Add(tryButton);
        bottom.Children.Add(hint);

        var rows = new StackPanel();
        void Row(string title, FrameworkElement content, bool first = false)
        {
            var t = UI.Label(title, Fonts.Body(12, FontWeights.SemiBold), DP.Ink2);
            t.Margin = new Thickness(0, first ? 0 : 14, 0, 5);
            rows.Children.Add(t);
            rows.Children.Add(content);
        }
        Row(Text.One("pets.persona.nickname"), Placeholder(nickname, Text.One("pets.persona.nickname.placeholder"), maxWidth: 260), first: true);
        Row(Text.One("pets.persona.catchphrases"), phrases);
        Row(Text.One("pets.persona.style"), Placeholder(style, Text.One("pets.persona.style.placeholder"), height: 52));
        Row(Text.One("pets.persona.relationship"), Placeholder(relationship, Text.One("pets.persona.relationship.placeholder")));
        Row(Text.One("pets.persona.examples"), Placeholder(examples, Text.One("pets.persona.examples.placeholder"), height: 62));
        bottom.Margin = new Thickness(0, 14, 0, 0);
        rows.Children.Add(bottom);

        var card = new Border
        {
            Child = rows, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(DP.Space.M + 2), CornerRadius = new CornerRadius(DP.Radius.M),
            Background = DP.B(DP.Surface), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
            Margin = new Thickness(0, 8, 0, 0),
        };
        var sp = new StackPanel();
        sp.Children.Add(UI.Label(Text.One("pets.persona.title"), DP.Caption, DP.Ink3));
        sp.Children.Add(card);
        AutomationProperties.SetName(sp, Text.One("pets.persona.title"));
        View = sp;

        Show(saved);
        Update(pet);
    }

    /// 页面刷新：能不能试听；别处改了人设（导入、以后模型写的初稿）且没在输入时，跟着显示
    public void Update(PetInfo pet)
    {
        bool canTry = pet.Status is not (PetStatus.Stored or PetStatus.Hidden);
        tryButton.IsEnabled = canTry;
        tryButton.ToolTip = Text.One(canTry ? "pets.persona.try.help" : "pets.persona.try.help.notOnDesk");
        var p = pet.Persona.Cleaned();
        if (!IsTyping && !p.Equals(saved)) { saved = p; Show(p); }
    }

    /// 存档：整理一下（去空白、截长度），和现在存的一样就不存
    public void Commit()
    {
        if (!newPhrase.IsKeyboardFocused) TakePendingPhrase();
        var p = new PetPersona
        {
            Nickname = nickname.Text,
            Catchphrases = catchphrases.ToList(),
            Style = style.Text,
            Relationship = relationship.Text,
            Examples = PetPersona.Lines(examples.Text),
        }.Cleaned();
        if (p.Equals(saved)) return;
        saved = p;
        save(p);
    }

    /// 自测：像是你把这些填进去（口头禅框里还留着没回车的一句）然后点了别处
    public void FillForTest(PetPersona p, string pendingPhrase = "")
    {
        Show(p);
        newPhrase.Text = pendingPhrase;
        Commit();
    }

    /// 自测：现在显示的
    public string NicknameShown => nickname.Text;
    public IReadOnlyList<string> PhrasesShown => catchphrases;
    public bool CanTry => tryButton.IsEnabled;

    // MARK: -

    void Show(PetPersona p)
    {
        nickname.Text = p.Nickname;
        style.Text = p.Style;
        relationship.Text = p.Relationship;
        examples.Text = string.Join("\n", p.Examples);
        catchphrases = p.Catchphrases.ToList();
        Phrases();
    }

    void Phrases()
    {
        phrases.Children.Clear();
        foreach (var c in catchphrases)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var t = UI.Label(c, Fonts.Body(12, FontWeights.Medium), DP.Ink);
            t.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(t);
            var x = UI.IconButton("xmark", Text.One("pets.persona.catchphrase.remove.help", ("口头禅", c)), 18, () =>
            {
                catchphrases.Remove(c);
                Phrases();
                Commit();
            });
            AutomationProperties.SetName(x, Text.One("pets.persona.catchphrase.remove.a11y", ("口头禅", c)));
            x.Margin = new Thickness(2, 0, -4, 0);
            row.Children.Add(x);
            phrases.Children.Add(new Border
            {
                Child = row, Height = 24, Padding = new Thickness(9, 0, 7, 0), Margin = new Thickness(0, 0, 6, 6),
                CornerRadius = new CornerRadius(12), Background = DP.B(DP.AccentSoft),
            });
        }
        if (catchphrases.Count < PetPersona.MaxCatchphrases)
        {
            newPhrasePlaceholder.Text = Text.One(catchphrases.Count == 0 ? "pets.persona.catchphrase.placeholder.first" : "pets.persona.catchphrase.placeholder.more");
            phrases.Children.Add(newPhraseBox);
        }
    }

    /// 输入框里打了还没回车的那句：收进口头禅
    void TakePendingPhrase()
    {
        var s = SwiftText.Trim(newPhrase.Text);
        newPhrase.Text = "";
        if (s.Length == 0 || catchphrases.Contains(s) || catchphrases.Count >= PetPersona.MaxCatchphrases) return;
        catchphrases.Add(s);
        Phrases();
    }

    TextBox Single(string a11y, int max)
    {
        var box = Bare(a11y);
        Clip(box, max);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        box.LostKeyboardFocus += (_, _) => Commit();
        return box;
    }

    TextBox Multi(string a11y, int? max)
    {
        var box = Bare(a11y);
        box.AcceptsReturn = true;
        box.TextWrapping = TextWrapping.Wrap;
        box.VerticalContentAlignment = VerticalAlignment.Top;
        box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        if (max is { } n) Clip(box, n);
        box.LostKeyboardFocus += (_, _) => Commit();
        return box;
    }

    /// 没有边框的输入框：外面那一圈（圆角、正在输入时描边变强调色）由 Placeholder 画，和 Mac FieldBox 一样
    static TextBox Bare(string a11y)
    {
        var box = new TextBox
        {
            FontFamily = DP.BodyText.Family, FontSize = DP.BodyText.Size,
            Foreground = DP.B(DP.Ink), Background = System.Windows.Media.Brushes.Transparent, CaretBrush = DP.B(DP.Ink),
            BorderThickness = new Thickness(0), Padding = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, a11y);
        return box;
    }

    /// 输入框 + 圆角的一圈 + 空着时的灰字
    static FrameworkElement Placeholder(TextBox box, string text, double? height = null, double? maxWidth = null)
    {
        bool multi = height != null;
        var g = new Grid();
        var p = UI.Label(text, DP.BodyText, DP.Ink3, wrap: multi, maxLines: multi ? 3 : 1);
        p.IsHitTestVisible = false;
        p.Margin = new Thickness(2, 0, 0, 0);      // TextBox 里的字本身离左边约 2 点
        p.VerticalAlignment = multi ? VerticalAlignment.Top : VerticalAlignment.Center;
        void Sync() => p.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.TextChanged += (_, _) => Sync();
        Sync();
        g.Children.Add(p);
        g.Children.Add(box);
        var frame = new Border
        {
            Child = g, Padding = new Thickness(8, 5, 8, 5), CornerRadius = new CornerRadius(DP.Radius.S),
            Background = DP.B(DP.Raised), BorderBrush = DP.B(DP.Hairline), BorderThickness = new Thickness(0.5),
            HorizontalAlignment = maxWidth == null ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            Cursor = Cursors.IBeam,
        };
        if (maxWidth is { } w) frame.Width = w;
        if (height is { } h) frame.Height = h + 10;
        else frame.MinHeight = 30;
        box.GotKeyboardFocus += (_, _) => { frame.BorderBrush = DP.B(DP.Accent); frame.BorderThickness = new Thickness(1.5); };
        box.LostKeyboardFocus += (_, _) => { frame.BorderBrush = DP.B(DP.Hairline); frame.BorderThickness = new Thickness(0.5); };
        frame.MouseLeftButtonDown += (_, _) => box.Focus();
        return frame;
    }

    /// 超过字数就截掉（按「字」算，表情符号算一个）
    static void Clip(TextBox box, int n)
    {
        box.TextChanged += (_, _) =>
        {
            if (SwiftText.Count(box.Text) <= n) return;
            box.Text = SwiftText.Prefix(box.Text, n);
            box.CaretIndex = box.Text.Length;
        };
    }
}
