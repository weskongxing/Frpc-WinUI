using System.Diagnostics;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace FrpcWinUI;

public sealed partial class MainPage
{
    readonly Stopwatch uptime = new();
    readonly DispatcherTimer uptimeTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly TextBlock[] timeValues = new TextBlock[4];
    StackPanel? uptimePanel;
    TextBlock startLabel = null!;
    DateTime sessionStart;

    void InitializeUptime()
    {
        uptimeTimer.Tick += (_, _) => ShowElapsed();
        MainWindow.Current.AppWindow.Changed += (_, args) =>
        {
            if (!exiting && (args.DidVisibilityChange || args.DidPresenterChange)) UpdateUptime();
        };
        MainWindow.Current.Closed += (_, _) =>
        {
            uptimeTimer.Stop();
            uptime.Reset();
        };
    }

    void BuildUptime()
    {
        uptimePanel = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
        uptimePanel.Children.Add(Label("运行时间", 20));
        var grid = new Grid { ColumnSpacing = 10 };
        string[] units = ["天", "时", "分", "秒"];
        for (int i = 0; i < units.Length; i++)
        {
            grid.ColumnDefinitions.Add(new());
            var card = new StackPanel
            {
                Background = (Brush)ResourcesOrDefault("CardBackgroundFillColorDefaultBrush"),
                CornerRadius = new(8), Padding = new(6, 18, 6, 18), Spacing = 4
            };
            var value = timeValues[i] = Label("00", 52);
            value.FontWeight = Microsoft.UI.Text.FontWeights.SemiLight;
            value.TextWrapping = TextWrapping.NoWrap;
            card.Children.Add(new Viewbox { Height = 68, StretchDirection = StretchDirection.DownOnly, Child = value });
            var unit = Label(units[i]);
            unit.HorizontalAlignment = HorizontalAlignment.Center;
            unit.Opacity = .75;
            card.Children.Add(unit);
            Grid.SetColumn(card, i);
            grid.Children.Add(card);
        }
        uptimePanel.Children.Add(grid);
        startLabel = Label("", 13);
        startLabel.Opacity = .72;
        uptimePanel.Children.Add(startLabel);
        Body.Children.Add(uptimePanel);
    }

    void UpdateUptime()
    {
        if (exiting) return;
        if (active.Count > 0 && !uptime.IsRunning)
        {
            sessionStart = DateTime.Now;
            uptime.Start();
        }
        // A settings change can briefly leave no process while a group restarts.
        if (active.Count == 0 && !(syncing && connected)) uptime.Reset();
        if (uptimePanel == null) return;
        uptimePanel.Visibility = uptime.IsRunning ? Visibility.Visible : Visibility.Collapsed;
        var window = MainWindow.Current.AppWindow;
        if (!uptime.IsRunning || !window.IsVisible ||
            window.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized })
        {
            uptimeTimer.Stop();
            return;
        }
        startLabel.Text = $"{L("启动于")}  {sessionStart:yyyy-MM-dd HH:mm:ss}";
        ShowElapsed();
        if (!uptimeTimer.IsEnabled) uptimeTimer.Start();
    }

    void ShowElapsed()
    {
        var elapsed = uptime.Elapsed;
        timeValues[0].Text = elapsed.Days.ToString("D2");
        timeValues[1].Text = elapsed.Hours.ToString("D2");
        timeValues[2].Text = elapsed.Minutes.ToString("D2");
        timeValues[3].Text = elapsed.Seconds.ToString("D2");
    }
}
