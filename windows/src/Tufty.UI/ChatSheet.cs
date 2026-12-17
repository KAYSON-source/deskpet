using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Tufty.Core;

namespace Tufty.UI;

/// 聊天输入框出图用：空的、打了字的、等它回话、带一行小字，照片桌宠和内置团子各一个（开发、自测用）
public static class ChatSheet
{
    public const double Width = ChatBox.Width * 2 + 100;

    public static FrameworkElement Build(ImageSource? photoHead, ImageSource? dango)
    {
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(24) };
        void Add(string name, ImageSource? head, string text = "", bool waiting = false, string? note = null, string? action = null)
        {
            var m = new ChatModel { PetName = name, Head = head, Text = text, Waiting = waiting, Note = note, NoteAction = action };
            var v = new ChatBox(m).View;
            v.Margin = new Thickness(12);
            v.VerticalAlignment = VerticalAlignment.Top;
            grid.Children.Add(v);
        }
        string dangoName = Text.One("app.default_pet.name");
        Add(dangoName, dango);
        Add("小诗", photoHead);
        Add(dangoName, dango, "今天好累，陪我说说话");
        Add("小诗", photoHead, waiting: true);
        Add(dangoName, dango, note: Text.One("app.chat.note.voice_off"), action: Text.One("app.chat.note.go_settings"));
        Add("一个名字特别长的桌宠", null);
        return new Border { Child = grid, Background = Sticker.Paper(), Width = Width };
    }
}
