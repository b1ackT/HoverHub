using System.IO;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HoverHub.App;
internal static class CombatIconRenderer
{
    private static readonly Dictionary<string,(DateTime Time,ImageSource Image)> cache=new(StringComparer.OrdinalIgnoreCase);
    internal static ImageSource Load(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith("\\\\",StringComparison.Ordinal)||!path.EndsWith(".png",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请选择本机 PNG 图标");
        var info=new FileInfo(path);if(info.Length is<8 or>2*1024*1024)throw new InvalidDataException("PNG 图标不能超过 2 MiB");
        if(cache.TryGetValue(path,out var stored)&&stored.Time==info.LastWriteTimeUtc)return stored.Image;
        using var stream=File.OpenRead(path);Span<byte> signature=stackalloc byte[8];stream.ReadExactly(signature);
        if(!signature.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}))throw new InvalidDataException("文件不是 PNG");stream.Position=0;
        var decoder=BitmapDecoder.Create(stream,BitmapCreateOptions.DelayCreation,BitmapCacheOption.None);
        if(decoder.Frames[0].PixelWidth>2048||decoder.Frames[0].PixelHeight>2048)throw new InvalidDataException("图标最大尺寸为 2048×2048");stream.Position=0;
        var image=new BitmapImage();image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;image.DecodePixelWidth=128;image.StreamSource=stream;image.EndInit();image.Freeze();
        if(cache.Count>=8)cache.Remove(cache.Keys.First());cache[path]=(info.LastWriteTimeUtc,image);return image;
    }
    internal static string Import(string path)
    {
        _=Load(path);byte[] bytes=File.ReadAllBytes(path);string folder=Path.Combine(FileLog.DirectoryPath,"combat-icons");Directory.CreateDirectory(folder);
        string target=Path.Combine(folder,Convert.ToHexStringLower(SHA256.HashData(bytes))+".png");if(!File.Exists(target))File.WriteAllBytes(target,bytes);return target;
    }
    internal static FrameworkElement? Create(string style,string path,double size,out string error)
    {
        error="";if(style=="none")return null;
        if(style=="custom")
        {
            try{return new Image{Source=Load(path),Width=size,Height=size,Stretch=Stretch.Uniform,IsHitTestVisible=false};}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException or System.Runtime.InteropServices.COMException){error=e.Message;style="x";}
        }
        var canvas=new Canvas{Width=48,Height=48};
        Geometry shape=style switch
        {
            "cross"=>Geometry.Parse("M 24,4 L24,17 M24,31 L24,44 M4,24 L17,24 M31,24 L44,24"),
            "diamond"=>Geometry.Parse("M24,5 L43,24 L24,43 L5,24 Z"),
            "dot"=>new EllipseGeometry(new Point(24,24),4,4),
            "star"=>Geometry.Parse("M24,3 L30,17 L45,18 L34,28 L38,44 L24,36 L10,44 L14,28 L3,18 L18,17 Z"),
            _=>Geometry.Parse("M7,7 L18,18 M30,30 L41,41 M7,41 L18,30 M30,18 L41,7")
        };
        canvas.Children.Add(new System.Windows.Shapes.Path{Data=shape,Stroke=Brushes.White,Fill=style=="dot"?Brushes.White:null,StrokeThickness=2,StrokeLineJoin=PenLineJoin.Round});
        return new Viewbox{Width=size,Height=size,Child=canvas,Stretch=Stretch.Uniform,IsHitTestVisible=false};
    }
}
