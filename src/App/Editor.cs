using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using System.Text.RegularExpressions;
using Windows.UI;
namespace FrpcWinUI;

public sealed partial class MainPage
{
    async void Edit(string key)
    {
        try
        {
            var before = ReadProfile(key);
            var box = new TextBox { Text = before, AcceptsReturn = true, Height = 300, FontFamily = new FontFamily("Consolas"), IsSpellCheckEnabled = false, TextWrapping = TextWrapping.NoWrap };
            ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            var panel = new StackPanel { Spacing = 6, MinWidth = 390 };
            var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            var find = new TextBox { PlaceholderText = L("查找"), Width = 105 };
            var replacement = new TextBox { PlaceholderText = L("替换"), Width = 105 };
            var info = Label("", 12);
            var preview = new RichTextBlock { IsTextSelectionEnabled = true, FontFamily = new FontFamily("Consolas") };
            var scroll = new ScrollViewer { Content = preview, Height = 300, Visibility = Visibility.Collapsed };
            bar.Children.Add(find); bar.Children.Add(replacement);
            bar.Children.Add(Btn("下一个", () =>
            {
                if (find.Text == "") return;
                var index = box.Text.IndexOf(find.Text, Math.Min(box.SelectionStart + box.SelectionLength, box.Text.Length), StringComparison.Ordinal);
                if (index < 0) index = box.Text.IndexOf(find.Text, StringComparison.Ordinal);
                if (index < 0) { info.Text = L("未找到"); return; }
                box.Focus(FocusState.Programmatic); box.Select(index, find.Text.Length);
            }));
            bar.Children.Add(Btn("全部替换", () =>
            {
                if (find.Text.Length == 0 || scroll.Visibility == Visibility.Visible) return;
                var text = box.Text.Replace(find.Text, replacement.Text);
                box.SelectAll(); box.SelectedText = text;
            }));
            var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            modes.Children.Add(Btn("撤销", () => { if (box.CanUndo) box.Undo(); }));
            modes.Children.Add(Btn("重做", () => { if (box.CanRedo) box.Redo(); }));
            modes.Children.Add(Btn("行号与高亮", () =>
            {
                if (scroll.Visibility == Visibility.Visible)
                {
                    box.Visibility = Visibility.Visible; scroll.Visibility = Visibility.Collapsed; return;
                }
                preview.Blocks.Clear();
                var para = new Paragraph(); preview.Blocks.Add(para);
                var lines = box.Text.ReplaceLineEndings("\n").Split('\n');
                var syntax = new Regex(@"(""[^""]*""|'[^']*'|#.*|\b(?:true|false|\d+)\b)");
                int line = 0;
                if (lines.Length > 2000 || box.Text.Length > 150000) { info.Text = "配置过大，已停用预览"; return; }
                foreach (var text in lines)
                {
                    para.Inlines.Add(new Run { Text = (++line).ToString().PadLeft(4) + "   ", Foreground = accent });
                    int i = 0;
                    foreach (var piece in syntax.Split(text))
                    {
                        if (piece.Length != 0)
                        {
                            var run = new Run { Text = piece };
                            if (i % 2 != 0) run.Foreground = piece[0] == '#' ? new SolidColorBrush(Color.FromArgb(255, 95, 155, 120)) : accent;
                            para.Inlines.Add(run);
                        }
                        i++;
                    }
                    para.Inlines.Add(new LineBreak());
                }
                box.Visibility = Visibility.Collapsed; scroll.Visibility = Visibility.Visible;
            }));
            panel.Children.Add(bar); panel.Children.Add(modes); panel.Children.Add(box); panel.Children.Add(scroll); panel.Children.Add(info);
            var dialog = Dialog(Path.GetFileName(key), panel);
            dialog.PrimaryButtonClick += (_, e) =>
            {
                try
                {
                    if (before != ReadProfile(key)) throw new IOException("磁盘内容已变更，请取消并重新加载");
                    WriteProfile(key, box.Text.ReplaceLineEndings());
                }
                catch (Exception ex) { e.Cancel = true; info.Text = ex.Message; }
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                Render(); if (active.ContainsKey(key)) Warn("重启实例后生效。");
            }
        }
        catch (Exception ex) { Warn(ex.Message); }
    }
}
