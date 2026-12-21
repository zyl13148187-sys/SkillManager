namespace SkillManager;
static class Atmosphere {
    static Color ColorOf(string hex)=>((SolidColorBrush)B(hex)).Color;
    public static Brush Sky(){
        if(!Dark)return new LinearGradientBrush(ColorOf("#EFF4FF"),ColorOf("#FCF8F6"),20);
        var group=new DrawingGroup();
        var surface=new RectangleGeometry(new Rect(0,0,1,1));
        void Layer(Brush b)=>group.Children.Add(new GeometryDrawing(b,null,surface));
        Layer(new LinearGradientBrush(ColorOf("#10162D"),ColorOf("#0C0D17"),64));
        void Glow(double x,double y,double rx,double ry,string color){
            var c=ColorOf(color);
            Layer(new RadialGradientBrush(c,Color.FromArgb(0,c.R,c.G,c.B)){Center=new(x,y),GradientOrigin=new(x,y),RadiusX=rx,RadiusY=ry});
        }
        Glow(.43,.22,.39,.63,"#B5274899");
        Glow(.82,.31,.36,.60,"#885C2D14");
        Glow(.26,.98,.38,.56,"#66223B64");
        var canvas=new DrawingBrush(group){Stretch=Stretch.Fill};canvas.Freeze();return canvas;
    }
    public static LinearGradientBrush Primary()=>new(ColorOf("#315DEF"),ColorOf("#477FFB"),15);
    public static TextBlock Heading(string value,double size){
        var label=Txt(value,size,Ink,true);
        label.FontWeight=FontWeights.Bold;label.HorizontalAlignment=H.Left;
        label.Foreground=new LinearGradientBrush(new GradientStopCollection{
            new(ColorOf(Dark?"#6593FF":"#2756D9"),0),new(ColorOf(Dark?"#8BAFFF":"#5173D9"),.51),
            new(ColorOf(Dark?"#FF934E":"#C25416"),1)},0);
        return label;
    }
    public static FrameworkElement Logo(){
        var grid=new Grid{Width=36,Height=36};
        grid.Children.Add(new System.Windows.Shapes.Ellipse{Stroke=new LinearGradientBrush(ColorOf("#487DFF"),ColorOf("#FF904F"),38),StrokeThickness=1.5,Fill=B(Dark?"#18284A":"#E6EDFF")});
        var icon=Icon("\uE81E",Blue,18);icon.HorizontalAlignment=H.Center;
        grid.Children.Add(icon);
        return grid;
    }
}
sealed partial class Main {
    FrameworkElement Header(string sub){
        var title=Atmosphere.Heading(Pages[page],page==9?31:28);
        var summary=Txt(sub,13,Muted).M(0,5);
        if(page==9){
            var mark=Badge(T("技能探索","Discover"),Blue);
            return GridOf("* a",Stack(Row(title,mark.M(14,5)),summary),headActions).M(1,0,1,19);
        }
        return GridOf("* a",Stack(title,summary),headActions).M(0,0,0,19);
    }
}
