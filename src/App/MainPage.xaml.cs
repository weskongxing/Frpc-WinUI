using System.Diagnostics;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Composition.SystemBackdrops;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace FrpcWinUI;

public sealed partial class MainPage : Page
{
    static readonly string Root = AppContext.BaseDirectory;
    static readonly string Data = Path.Combine(Root,"data");
    static readonly string Settings = Path.Combine(Data,"settings.json");
    readonly Dictionary<string,Process> active = new();
    readonly Queue<string> logs = new();
    readonly Dictionary<string,TextBlock> states = new();
    readonly TextBlock summary = Label("",26);
    readonly TextBlock console = Label("",13);
    string tab="首页";
    class Options {
        public bool MinTray {get;set;} public bool CloseTray {get;set;}=true; public bool Banner {get;set;}=true;
        public int Theme {get;set;}
        public int Material {get;set;}
        public List<string> Files {get;set;}=new();
    }
    Options prefs = new();
    bool writable;
    public MainPage(){
        InitializeComponent();
        try{
            Directory.CreateDirectory(Data);
            if(File.Exists(Settings)) prefs=JsonSerializer.Deserialize<Options>(File.ReadAllText(Settings))??new();
            writable=true;
        }catch(Exception ex){Warn(ex.Message);}
        Appearance();
        SetupTray();Nav.SelectionChanged+=(_,e)=>{
            tab=e.IsSettingsSelected?"设置":(e.SelectedItem as NavigationViewItem)?.Content?.ToString()??"首页";
            Render();
        };
        Nav.SelectedItem=Nav.MenuItems[0];
        MainWindow.Current.Closed+=(_,_)=>{foreach(var p in active.Values.ToArray())Stop(p);};
    }
    void Warn(string msg){Notice.Message=msg;Notice.IsOpen=true;}
    void Save(){
        if(!writable){Warn("无法保存，请检查 data 目录与设置文件。");return;}
        try{
            File.WriteAllText(Settings+".tmp",JsonSerializer.Serialize(prefs));
            File.Move(Settings+".tmp",Settings,true);
        }catch(Exception ex){Warn(ex.Message);}
    }
    static TextBlock Label(string s,double size=14)=>new(){Text=s,FontSize=size,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
    static Button Btn(string s,Action a,bool accent=false){
        var b=new Button{Content=s,VerticalAlignment=VerticalAlignment.Center};
        if(accent)b.Style=(Style)Application.Current.Resources["AccentButtonStyle"];
        b.Click+=(_,_)=>a();return b;
    }
    void Row(string title,string detail,FrameworkElement control){
        var grid=new Grid{Padding=new Thickness(16),ColumnSpacing=12,CornerRadius=new CornerRadius(7),Background=(Brush)ResourcesOrDefault("CardBackgroundFillColorDefaultBrush")};
        grid.ColumnDefinitions.Add(new());
        grid.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var stack=new StackPanel{Spacing=3};
        stack.Children.Add(Label(title,16));
        var desc=Label(detail,12);desc.Opacity=.75;stack.Children.Add(desc);
        grid.Children.Add(stack);Grid.SetColumn(control,1);grid.Children.Add(control);Body.Children.Add(grid);
    }
    object ResourcesOrDefault(string key)=>Application.Current.Resources[key];
    void Appearance(){
        ((FrameworkElement)MainWindow.Current.Content).RequestedTheme=(ElementTheme)prefs.Theme;
        MainWindow.Current.SystemBackdrop=prefs.Material switch{
            0 or 1 when MicaController.IsSupported()=>new MicaBackdrop{Kind=prefs.Material==1?MicaKind.BaseAlt:MicaKind.Base},
            2 when DesktopAcrylicController.IsSupported()=>new DesktopAcrylicBackdrop(),
            _=>null
        };
    }
    void Pick(string title,string desc,string[] choices,int index,Action<int> change){
        var box=new ComboBox{ItemsSource=choices,SelectedIndex=index,MinWidth=130,VerticalAlignment=VerticalAlignment.Center};
        box.SelectionChanged+=(_,_)=>{change(box.SelectedIndex);Save();Appearance();};
        Row(title,desc,box);
    }
    void Render(){
        Heading.Text=tab;Tools.Children.Clear();Body.Children.Clear();states.Clear();Scroller.ChangeView(null,0,null);
        if(tab=="设置"){ Behavior();
            Body.Children.Add(Label("外观和布局",19));
            Pick("主题","应用的显示模式",["跟随系统","浅色","深色"],prefs.Theme,v=>prefs.Theme=v);
            Pick("窗口材质","系统不支持时使用纯色",["Mica","Mica Alt","亚克力","纯色"],prefs.Material,v=>prefs.Material=v);
            var sw=new ToggleSwitch{IsOn=prefs.Banner};
            sw.Toggled+=(_,_)=>{prefs.Banner=sw.IsOn;Save();};
            Row("首页横幅","显示运行概况",sw);return;
        }
        if(tab=="关于"){Body.Children.Add(Label("Frpc WinUI   0.0.1",22));Body.Children.Add(Label("Windows x64   ·   开发预览"));return;}
        if(tab=="日志"){
            console.IsTextSelectionEnabled=true;Body.Children.Add(console);return;
        }
        Tools.Children.Add(Btn("导入配置",Import,true));
        if(tab=="首页"){
            Tools.Children.Add(Btn("全部启动",()=>{foreach(var f in prefs.Files)Start(f);}));
            Tools.Children.Add(Btn("全部停止",()=>{foreach(var p in active.Values.ToArray())Stop(p);}));
            if(prefs.Banner){
                var banner=new Grid{Padding=new Thickness(24,32,24,32),CornerRadius=new CornerRadius(9)};
                var bg=new LinearGradientBrush{EndPoint=new Windows.Foundation.Point(1,0.5)};
                bg.GradientStops.Add(new(){Color=Windows.UI.Color.FromArgb(255,14,55,69)});
                bg.GradientStops.Add(new(){Offset=1,Color=Windows.UI.Color.FromArgb(255,36,75,127)});
                banner.Background=bg;summary.Foreground=new SolidColorBrush(Microsoft.UI.Colors.White);
                banner.Children.Add(summary);Body.Children.Add(banner);
            }
        }
        if(prefs.Files.Count==0)Body.Children.Add(Label("还没有实例。请选择本地 TOML、YAML 或 JSON 文件。",16));
        foreach(var f in prefs.Files){
            var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8};
            states[f]=Label("");actions.Children.Add(states[f]);
            if(tab=="实例")actions.Children.Add(Btn("编辑",()=>Edit(f)));
            actions.Children.Add(Btn("启停",()=>{if(active.TryGetValue(f,out var proc))Stop(proc);else Start(f);}));
            Row(Path.GetFileNameWithoutExtension(f),f,actions);
        }
        Refresh();
    }
    void Refresh(){
        summary.Text=$"{active.Count} 个进程运行中    /    {prefs.Files.Count} 个实例";
        foreach(var (key,view) in states)view.Text=active.ContainsKey(key)?"运行中":"已停止";
    }
    async void Import(){
        try{
            var pick=new FileOpenPicker();
            InitializeWithWindow.Initialize(pick,WindowNative.GetWindowHandle(MainWindow.Current));
            foreach(var ext in new[]{".toml",".yaml",".yml",".json"})pick.FileTypeFilter.Add(ext);
            var file=await pick.PickSingleFileAsync();if(file==null)return;
            var dst=Path.Combine("data","configs",Guid.NewGuid().ToString("N"),file.Name);
            var path=Path.Combine(Root,dst);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(file.Path,path);
            prefs.Files.Add(dst);Save();Render();
            Warn("已导入主文件副本。若引用其他文件，请在启动前检查相对路径。");
        }catch(Exception ex){Warn(ex.Message);}
    }
    async void Edit(string key){
        try{
            var path=Path.Combine(Root,key);
            var box=new TextBox{Text=File.ReadAllText(path),AcceptsReturn=true,MinWidth=400,Height=360,FontFamily=new FontFamily("Consolas")};
            var dialog=new ContentDialog{XamlRoot=XamlRoot,Title=Path.GetFileName(key),Content=box,PrimaryButtonText="保存",CloseButtonText="取消"};
            if(await dialog.ShowAsync()==ContentDialogResult.Primary){
                File.WriteAllText(path+".tmp",box.Text.ReplaceLineEndings());
                File.Replace(path+".tmp",path,path+".bak");
                if(active.ContainsKey(key))Warn("重启实例后生效。");
            }
        }catch(Exception ex){Warn(ex.Message);}
    }
    void Log(string line){
        if(logs.Count>=500)logs.Dequeue();
        logs.Enqueue(line);console.Text=string.Join(Environment.NewLine,logs);
    }
    void Stop(Process proc){
        try{if(!proc.HasExited)proc.Kill(true);}catch(Exception ex){Warn(ex.Message);}
    }
    void Start(string key){
        if(active.ContainsKey(key))return;
        var path=Path.GetFullPath(key,Root);
        var name=Path.GetFileName(key);
        var proc=new Process{StartInfo=new ProcessStartInfo(Path.Combine(Root,"frpc.exe")){
            WorkingDirectory=Path.GetDirectoryName(path)!,ArgumentList={"-c",path},UseShellExecute=false,
            CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        },EnableRaisingEvents=true};
        void Line(object _,DataReceivedEventArgs e){
            if(e.Data is string s)DispatcherQueue.TryEnqueue(()=>Log(name+"   "+(System.Text.RegularExpressions.Regex.IsMatch(s,"(?i)token|password|secret")?"[敏感内容已隐藏]":s)));
        }
        proc.OutputDataReceived+=Line;proc.ErrorDataReceived+=Line;
        proc.Exited+=(_,_)=>DispatcherQueue.TryEnqueue(()=>{
            if(active.GetValueOrDefault(key)!=proc)return;
            active.Remove(key);Log(name+"   已退出 "+proc.ExitCode);proc.Dispose();Refresh();
        });
        try{
            proc.Start();active[key]=proc;proc.BeginOutputReadLine();proc.BeginErrorReadLine();Refresh();
        }catch(Exception ex){if(active.ContainsKey(key))Stop(proc);else proc.Dispose();Warn(ex.Message);}
    }
}

