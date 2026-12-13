using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

/// 创建向导的界面：每一步都搭得起来，「下一步」跟着规则亮 / 灰，快捷键管用
public class CreatePageTests
{
    static FrameworkElement Lay(CreatePage p)
    {
        var v = p.View;
        v.Measure(new Size(920, 680));
        v.Arrange(new Rect(0, 0, 920, 680));
        v.UpdateLayout();
        return v;
    }

    static IEnumerable<string> Texts(FrameworkElement v) => PanelViewTests.Find<TextBlock>(v).Select(t => t.Text);

    static Button ButtonWith(FrameworkElement v, string text) =>
        PanelViewTests.Find<Button>(v).Single(b => PanelViewTests.Find<TextBlock>(b).Any(t => t.Text == text));

    [Fact]
    public void EveryStepBuildsAndNextFollowsTheRules() => Sta.Run(() =>
    {
        foreach (var lang in Text.All)
        {
            Text.Use(lang);
            var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new CreateModelTests.FakeEditor()), defaultName: "团团");
            var page = new CreatePage(m);
            string next = Text.One("create.footer.next");

            // 照片：没选照片，「下一步」灰着，底下说为什么
            var v = Lay(page);
            Assert.False(ButtonWith(v, next).IsEnabled);
            Assert.Contains(Text.One("create.blocker.noPhoto"), Texts(v));
            Assert.Contains(Text.One("create.photo.choose"), Texts(v));

            // 选好照片：自动到修图
            m.Load("x.jpg");
            v = Lay(page);
            Assert.Equal(CreateStep.TouchUp, m.Step);
            Assert.True(ButtonWith(v, next).IsEnabled);
            Assert.False(ButtonWith(v, Text.One("create.touchUp.undo")).IsEnabled);

            // 擦光了：不能往下走
            for (int i = 0; i < 10; i++) { m.StrokeBegan(new Point(0.5, 0.5)); m.StrokeEnded(); }
            v = Lay(page);
            Assert.False(ButtonWith(v, next).IsEnabled);
            Assert.Contains(Text.One("create.blocker.erasedAll"), Texts(v));
            Assert.True(ButtonWith(v, Text.One("create.touchUp.undo")).IsEnabled);
            m.Undo();
            v = Lay(page);
            Assert.True(ButtonWith(v, next).IsEnabled);

            // 头部：框和「头」字标签都在
            m.Next();
            v = Lay(page);
            Assert.Equal(CreateStep.Head, m.Step);
            Assert.Contains(Text.One("create.head.boxLabel"), Texts(v));
            Assert.Contains(Text.One("create.head.preview"), Texts(v));

            // 名字和性格：五种性格都在；名字清空就不能完成
            m.Next();
            v = Lay(page);
            Assert.Equal(CreateStep.Identity, m.Step);
            foreach (var p in Enum.GetValues<PetPersonality>()) Assert.Contains(p.Title(), Texts(v));
            var done = ButtonWith(v, Text.One("create.footer.done"));
            Assert.True(done.IsEnabled);
            PanelViewTests.Find<TextBox>(v).Single().Text = "   ";
            v = Lay(page);
            Assert.False(ButtonWith(v, Text.One("create.footer.done")).IsEnabled);
            Assert.Contains(Text.One("create.blocker.noName"), Texts(v));
        }
        Text.Use("zh-Hans");
    });

    [Fact]
    public void KeysAndCancelCard() => Sta.Run(() =>
    {
        Text.Use("zh-Hans");
        bool closed = false;
        var m = new CreateModel(_ => Task.FromResult<ICutoutEditing>(new CreateModelTests.FakeEditor())) { OnClose = () => closed = true };
        var page = new CreatePage(m);
        m.Load("x.jpg");

        // [ ] 调笔刷，Ctrl+Z 撤销，Ctrl+Y 重做
        double b = m.Brush;
        Assert.True(page.HandleKey(Key.OemCloseBrackets, ModifierKeys.None, typing: false));
        Assert.True(m.Brush > b);
        Assert.True(page.HandleKey(Key.OemOpenBrackets, ModifierKeys.None, typing: false));
        Assert.Equal(b, m.Brush, 6);
        m.StrokeBegan(new Point(0.5, 0.5)); m.StrokeEnded();
        Assert.True(page.HandleKey(Key.Z, ModifierKeys.Control, typing: false));
        Assert.False(m.CanUndo);
        Assert.True(page.HandleKey(Key.Y, ModifierKeys.Control, typing: false));
        Assert.True(m.CanUndo);
        // 打字的时候 [ ] 不抢
        Assert.False(page.HandleKey(Key.OemCloseBrackets, ModifierKeys.None, typing: true));

        // Esc：做过东西，先问；再按 Esc = 继续；点放弃才关
        Assert.True(page.HandleKey(Key.Escape, ModifierKeys.None, typing: false));
        var v = Lay(page);
        Assert.Contains(Text.One("create.cancel.confirm.title.new"), Texts(v));
        Assert.True(page.HandleKey(Key.Escape, ModifierKeys.None, typing: false));
        v = Lay(page);
        Assert.DoesNotContain(Text.One("create.cancel.confirm.title.new"), Texts(v));
        Assert.False(closed);
        m.RequestCancel();
        v = Lay(page);
        ButtonWith(v, Text.One("create.cancel.confirm.discard.new")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        Assert.True(closed);
    });
}
