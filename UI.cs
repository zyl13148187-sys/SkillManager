global using System.Windows;
global using System.Windows.Media;
global using System.Windows.Controls;
global using System.Windows.Input;
global using System.Windows.Media.Imaging;
global using static SkillManager.UI;
global using V=System.Windows.VerticalAlignment;
global using H=System.Windows.HorizontalAlignment;
using System.Windows.Markup;
using System.Windows.Automation;
namespace SkillManager;
static class UI {
    public static bool Dark;
    public static string Rail=>Dark?"#B310162A":"#F4F7FF";
    public static string Soft=>Dark?"#293656":"#EDF2FF";
    public static string Hot=>Dark?"#FFAC75":"#A55219";
    public static string Bg=>Dark?"#0F1325":"#F6F8FF";
    public static string Paper=>Dark?"#E41A2138":"#FFFFFF";
    public static string Ink=>Dark?"#F0F5FF":"#17223F";
    public static string Muted=>Dark?"#B1BED8":"#536280";
    public static string Edge=>Dark?"#38A3B7F0":"#D8E0F2";
    public static string Blue=>Dark?"#8CB3FF":"#315BCC";
    public static string Tint=>Dark?"#2A4077":"#DFE9FF";
    public static string Green=>Dark?"#8BE3BC":"#14744F";
    public static string Red=>Dark?"#FFADB1":"#BC4144";
    public static string Gold=>Dark?"#FFD28C":"#A0500D";
    public static string AppName=>T("Skill 管理器","Skill Manager");
    static readonly Dictionary<string,Brush> colors=[];
    public static Brush B(string s){
        if(!colors.TryGetValue(s,out var b)){b=(SolidColorBrush)new BrushConverter().ConvertFromString(s)!;b.Freeze();colors[s]=b;}
        return b;
    }
    static readonly ControlTemplate btn=(ControlTemplate)XamlReader.Parse("""
    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
        <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}" CornerRadius="7">
          <Grid><Border x:Name="hover" CornerRadius="6"/><ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center" HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" /></Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="hover" Property="Background" Value="#244779ED"/></Trigger>
          <Trigger Property="IsPressed" Value="True"><Setter TargetName="hover" Property="Background" Value="#44568BFF"/></Trigger>
          <Trigger Property="IsKeyboardFocused" Value="True"><Setter Property="BorderBrush" Value="#548DFF"/></Trigger>
          
        </ControlTemplate.Triggers>
    </ControlTemplate>
    """);
    public static TextBlock Txt(string text,double size=13,string? color=null,bool bold=false,bool wrap=false){
        var t=new TextBlock{Text=text,FontSize=size,Foreground=B(color??Ink),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,
            TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=V.Center};
        if(!wrap&&text.Length>12)t.ToolTip=text;
        return t;
    }
    public static TextBlock Icon(string glyph,string? color=null,double size=16){
        var t=Txt(glyph,size,color);t.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return t;
    }
    public static TItem M<TItem>(this TItem e,double l=0,double t=0,double r=0,double b=0)where TItem:FrameworkElement{e.Margin=new(l,t,r,b);return e;}
    public static StackPanel Stack(params UIElement[] a){var p=new StackPanel();foreach(var item in a)p.Children.Add(item);return p;}
    public static StackPanel Row(params UIElement[] a){var p=Stack(a);p.Orientation=Orientation.Horizontal;p.VerticalAlignment=V.Center;return p;}
    public static Grid GridOf(string widths,params UIElement[] a){
        var g=new Grid();
        foreach(var v in widths.Split(' ',StringSplitOptions.RemoveEmptyEntries))g.ColumnDefinitions.Add(new(){Width=v=="a"?GridLength.Auto:v.EndsWith('*')?new GridLength(v=="*"?1:int.Parse(v[..^1]),GridUnitType.Star):new GridLength(int.Parse(v))});
        for(int i=0;i<a.Length;i++){Grid.SetColumn(a[i],i);g.Children.Add(a[i]);}return g;
    }
    public static DockPanel Dock(UIElement top,UIElement center,UIElement? bottom=null){
        var d=new DockPanel();
        DockPanel.SetDock(top,System.Windows.Controls.Dock.Top);d.Children.Add(top);
        if(bottom!=null){DockPanel.SetDock(bottom,System.Windows.Controls.Dock.Bottom);d.Children.Add(bottom);}
        d.Children.Add(center);return d;
    }
    public static Border Box(UIElement child,string? fill=null,int rad=10,int pad=0,string? stroke=null)
        =>new(){Child=child,Background=B(fill??Paper),CornerRadius=new(rad),Padding=new(pad),BorderBrush=B(stroke??Edge),BorderThickness=new(stroke==null?0:1)};
    public static Button Btn(string text,Action action,string style="",string glyph="",string? tip=null){
        bool main=style=="main",nav=style is "nav" or "selected";
        string col=main||style=="selected"?"White":nav?Muted:style=="danger"?Red:style=="link"?Blue:Ink;
        var b=new Button{Template=btn,Content=glyph==""?Txt(text,13,col,true):text==""?Icon(glyph,col):Row(Icon(glyph,col).M(0,0,9),Txt(text,nav?14:13,col,true)),
            Background=main||style=="selected"?Atmosphere.Primary():B(style==""||style=="danger"?Paper:"Transparent"),
            Padding=new(nav?13:12,0,nav?9:12,0),Height=nav?40:36,Cursor=Cursors.Hand,BorderThickness=new(1),
            BorderBrush=B(style==""||style=="danger"?Edge:"Transparent"),VerticalAlignment=V.Center,HorizontalContentAlignment=nav?H.Left:H.Center,ToolTip=tip};
        b.IsEnabledChanged+=(_,_)=>b.Opacity=b.IsEnabled?1:0.48;
        AutomationProperties.SetName(b,tip??text);b.Click+=(_,_)=>action();return b;
    }
    public static CheckBox Tick(string text,bool check,Action<bool> change){
        var c=new CheckBox{Content=Txt(text),IsChecked=check,VerticalContentAlignment=V.Center,VerticalAlignment=V.Center,MinHeight=30,MinWidth=21,Cursor=Cursors.Hand};
        c.Click+=(_,_)=>change(c.IsChecked==true);return c;
    }
    public static TextBox Edit(string val="",bool multi=false,bool read=false){
        return new(){Text=val,Background=B(Paper),BorderBrush=B(Edge),Foreground=B(Ink),CaretBrush=B(Blue),BorderThickness=new(1),Padding=new(10,6,8,6),
            IsReadOnly=read,MinHeight=36,VerticalContentAlignment=multi?V.Top:V.Center,VerticalAlignment=multi?V.Stretch:V.Center,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,
            VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,AcceptsReturn=multi,FontSize=13};
    }
    public static ComboBox Combo(string[] data,int index,Action<int> choose){
        var cb=new ComboBox{ItemsSource=data,SelectedIndex=index,Height=36,Padding=new(9,5,5,5),VerticalContentAlignment=V.Center,
            FontSize=13,Background=B(Paper),Foreground=B(Ink),BorderBrush=B(Edge),MaxDropDownHeight=400};
        cb.SelectionChanged+=(_,_)=>choose(cb.SelectedIndex);return cb;
    }
    public static ScrollViewer Scroll(UIElement e)=>new(){Content=e,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
    public static string Glyph(int c)=>c switch{0=>"\uE943",1=>"\uE790",2=>"\uE8A5",3=>"\uE9D9",4=>"\uEA86",5=>"\uE713",6=>"\uE774",7=>"\uE8A1",_=>"\uE74C"};
    public static string Accent(int c)=> (Dark?new[]{"#96C1FF","#D4ADFF","#78DFC9","#FEC17D","#A3BBFF","#9AD4ED","#FFABB9","#D6BCFF","#CAD7EA"}:new[]{"#3860A6","#815490","#167465","#AA5B1C","#6252AD","#19718E","#A14558","#805982","#536662"})[c%9];
    public static string Faint(string col)=>(Dark?"#26":"#13")+col[1..];
    public static Border Badge(string s,string col){
        var t=Box(Txt(s,12,col,true).M(9,4,9,4),Faint(col),6);t.HorizontalAlignment=H.Left;t.VerticalAlignment=V.Center;return t;
    }
    public static void Open(string path){
        if(!Directory.Exists(path))return;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe"){ArgumentList={path},UseShellExecute=false});
    }
    public static void Theme(bool dark){
        Dark=dark;
        Application.Current.ThemeMode=dark?ThemeMode.Dark:ThemeMode.Light;
    }
    public static void Basic(Window w){
        w.FontFamily=new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI");w.FontSize=13;w.UseLayoutRounding=true;
        w.Background=B(Bg);w.Foreground=B(Ink);w.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        TextOptions.SetTextFormattingMode(w,TextFormattingMode.Display);
    }
}
