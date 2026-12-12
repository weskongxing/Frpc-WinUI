using Microsoft.UI.Xaml;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace FrpcWinUI;

/// <summary>
/// The application window. This hosts a Frame that displays pages. Add your
/// UI and logic to MainPage.xaml / MainPage.xaml.cs instead of here so you
/// can use Page features such as navigation events and the Loaded lifecycle.
/// </summary>
public sealed partial class MainWindow : Window
{
    public new static MainWindow Current { get; private set; } = null!; internal Microsoft.UI.Xaml.Controls.Button History => HistoryButton;
    internal Microsoft.UI.Xaml.Controls.TitleBar Caption => AppTitleBar;
    public MainWindow()
    {
        InitializeComponent(); Current = this; Title = "Frpc WinUI    0.9.0"; SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        CaptionArea.Loaded += (_, _) =>
        {
            PositionHistory();
            CaptionArea.XamlRoot.Changed += (_, _) => PositionHistory();
        };
        CaptionArea.SizeChanged += (_, _) => PositionHistory();

        AppWindow.SetIcon(System.IO.Path.Combine(AppContext.BaseDirectory, "Assets/AppIcon.ico"));

        // Navigate the root frame to the main page on startup.
        RootFrame.Navigate(typeof(MainPage));
    }

    void PositionHistory()
    {
        if (CaptionArea.XamlRoot is null) return;
        var scale = CaptionArea.XamlRoot.RasterizationScale;
        var inset = AppWindow.TitleBar.RightInset / scale;
        if (inset <= 0) inset = 138;
        HistoryButton.Width = inset / 3;
        HistoryButton.Margin = new Thickness(0, 0, inset, 0);
        AppTitleBar.Margin = new Thickness(0, 0, inset + HistoryButton.Width, 0);
    }
}
