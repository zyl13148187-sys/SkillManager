using System.Windows.Automation;
using System.Windows.Markup;
namespace SkillManager;
sealed partial class Main {
    record LineModel(Main Owner,Entry Entry);
    static readonly ControlTemplate lineTemplate=(ControlTemplate)XamlReader.Parse("""
    <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" TargetType="ListBoxItem">
      <ContentPresenter HorizontalAlignment="Stretch" VerticalAlignment="Stretch"/>
    </ControlTemplate>
    """);
    static ListBox VirtualList(){
        var style=new Style(typeof(ListBoxItem));
        style.Setters.Add(new Setter(Control.TemplateProperty,lineTemplate));
        style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty,H.Stretch));
        style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));
        style.Setters.Add(new Setter(FrameworkElement.MarginProperty,new Thickness(0)));
        var result=new ListBox{BorderThickness=new(0),Background=Brushes.Transparent,Padding=new(0),HorizontalContentAlignment=H.Stretch,ItemContainerStyle=style,
            ItemTemplate=new DataTemplate{VisualTree=new FrameworkElementFactory(typeof(SkillLine))}};
        VirtualizingPanel.SetIsVirtualizing(result,true);VirtualizingPanel.SetVirtualizationMode(result,VirtualizationMode.Recycling);
        VirtualizingPanel.SetScrollUnit(result,ScrollUnit.Pixel);
        VirtualizingPanel.SetCacheLength(result,new VirtualizationCacheLength(1,2));
        VirtualizingPanel.SetCacheLengthUnit(result,VirtualizationCacheLengthUnit.Item);
        ScrollViewer.SetCanContentScroll(result,true);ScrollViewer.SetHorizontalScrollBarVisibility(result,ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(result,ScrollBarVisibility.Visible);
        return result;
    }
    public sealed class SkillLine:Border {
        readonly TextBlock name=Txt("",14,Ink,true),category=Txt("",12,Muted),desc=Txt("",13.5,Muted,false,true),
            place=Txt("",12.5,Ink),origin=Txt("",11.5,Muted),flag=Txt("",12,null,true),icon=Icon("",null,18);
        readonly CheckBox check;
        readonly Border emblem,pill;
        LineModel? model;
        public SkillLine(){
            Height=71;BorderBrush=B(Edge);BorderThickness=new(0,1,0,0);
            check=Tick("",false,b=>{if(model==null)return;model.Entry.Pick=b;Paint();model.Owner.Actions();});
            desc.MaxHeight=41;desc.LineHeight=20;
            emblem=Box(icon,Soft,10,9);emblem.VerticalAlignment=V.Center;
            var title=GridOf("a *",emblem,Stack(name,category.M(0,4)).M(10));title.VerticalAlignment=V.Center;
            var loc=Stack(place,origin.M(0,4));loc.VerticalAlignment=V.Center;
            pill=Box(flag.M(8,4,8,4),Soft,6);pill.VerticalAlignment=V.Center;pill.HorizontalAlignment=H.Left;
            var arrow=Btn("",Show,"flat","\uE76C",T("查看详情","Details"));
            Child=GridOf(Cols,check,title.M(0,0,13),desc.M(0,0,18),loc.M(0,0,7),pill,arrow).M(15,0,9);
            MouseEnter+=(_,_)=>Paint();MouseLeave+=(_,_)=>Paint();
            MouseLeftButtonDown+=(_,a)=>{if(a.ClickCount==2){a.Handled=true;Show();}};
            DataContextChanged+=(_,a)=>{model=a.NewValue as LineModel;Refresh();};
        }
        void Show(){if(model!=null)model.Owner.Details(model.Entry);}
        void Paint()=>Background=B(model?.Entry.Pick==true?Tint:IsMouseOver?Soft:"Transparent");
        public void SyncTick(){if(model==null)return;check.IsChecked=model.Entry.Pick;Paint();}
        public void Refresh(){
            if(model==null)return;
            var e=model.Entry;
            SyncTick();
            AutomationProperties.SetName(check,e.Name);
            var col=Accent(e.Cat);icon.Text=Glyph(e.Cat);icon.Foreground=B(col);emblem.Background=B(Faint(col));
            name.Text=e.Name;name.ToolTip=e.Name;
            category.Text=e.Category+(e.Dup?T("   ·   重复","   ·   Copy"):"");
            desc.Text=model.Owner.page==1?(e.Problem!=""?e.Problem:Short(e.Before)+"  →  "+Short(e.Remote)+"\n"+e.Why):e.Info;
            desc.ToolTip=desc.Text;
            place.Text=e.Location;origin.Text=e.M.Provider!=""?e.M.Provider:e.M.Local?T("自建","Personal"):e.M.Source!=""?(Path.IsPathFullyQualified(e.M.Source)?T("本地目录","Folder"):"GitHub"):e.Kind is 3 or 4?"OpenAI":T("未关联","Unlinked");
            place.ToolTip=e.Dir+"\n"+e.Audience;origin.ToolTip=e.M.Source==""?null:e.M.Source;
            string color=e.Reason switch{0 or 6=>Green,1=>Blue,5=>Red,9 or 10 or 12=>Gold,_=>Muted};
            flag.Text=e.State;flag.Foreground=B(color);pill.Background=B(Faint(color));
        }
    }
}
