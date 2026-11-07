using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Xml.Linq;

namespace HoverHub.App;

// Native WPF equivalents of the supplied kit; no WebView or SVG runtime dependency.
internal static class AmbientDesign
{
    private static readonly JsonDocument tokens=ReadTokens();
    private static JsonDocument ReadTokens(){using var stream=Open("tokens.json");return JsonDocument.Parse(stream);}
    private static readonly Dictionary<string,ImageSource> icons=[];
    internal static double Time(string name)=>tokens.RootElement.GetProperty("animationMs").GetProperty(name).GetDouble();
    private static Stream Open(string name)=>typeof(AmbientDesign).Assembly.GetManifestResourceStream("HoverHub.App.Assets.Ambient."+name)??throw new InvalidOperationException("Missing design asset: "+name);
    internal static ImageSource IconSource(string name)
    {
        if(icons.TryGetValue(name,out var cached))return cached;
        using var stream=Open(name+".svg");var svg=XDocument.Load(stream).Root!;var group=new DrawingGroup();
        double Number(XElement element,string key,double fallback=0)=>double.TryParse(element.Attribute(key)?.Value,NumberStyles.Float,CultureInfo.InvariantCulture,out double value)?value:fallback;
        foreach(var element in svg.Elements())
        {
            Geometry? geometry=element.Name.LocalName switch
            {
                "path"=>Geometry.Parse(element.Attribute("d")!.Value),
                "circle"=>new EllipseGeometry(new Point(Number(element,"cx"),Number(element,"cy")),Number(element,"r"),Number(element,"r")),
                "ellipse"=>new EllipseGeometry(new Point(Number(element,"cx"),Number(element,"cy")),Number(element,"rx"),Number(element,"ry")),_=>null
            };
            if(geometry==null)continue;
            string stroke=element.Attribute("stroke")?.Value??svg.Attribute("stroke")?.Value??"none";
            string fill=element.Attribute("fill")?.Value??svg.Attribute("fill")?.Value??"none";
            var brush=new SolidColorBrush(stroke=="none"?Colors.Transparent:(Color)ColorConverter.ConvertFromString(stroke)){Opacity=Number(element,"stroke-opacity",1)};
            var pen=stroke=="none"?null:new Pen(brush,1.75){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round};
            group.Children.Add(new GeometryDrawing(fill=="none"?null:new SolidColorBrush((Color)ColorConverter.ConvertFromString(fill)),pen,geometry));
        }
        // Preserve the SVG viewBox, so all icons share the same apparent size.
        group.Children.Add(new GeometryDrawing(Brushes.Transparent,null,new RectangleGeometry(new Rect(0,0,24,24))));
        var image=new DrawingImage(group);image.Freeze();icons[name]=image;return image;
    }
    internal static Image Icon(string name,double size=17)=>new(){Source=IconSource(name),Width=size,Height=size,IsHitTestVisible=false};
}
