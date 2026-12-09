using System.IO;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace HoverHub.App;

/// <summary>One frozen, embedded CC0 F-15 mesh shared by both existing WPF scenes.</summary>
internal static class AircraftModel
{
    private static readonly Lazy<Model3DGroup> Template = new(Load);
    internal static Model3D Create() => Template.Value.Clone();

    private static Model3DGroup Load()
    {
        using var stream = typeof(AircraftModel).Assembly.GetManifestResourceStream("HoverHub.App.Assets.Aircraft.f15.mesh.json")
            ?? throw new InvalidDataException("Embedded F-15 model is missing.");
        using var document = JsonDocument.Parse(stream);
        var group = new Model3DGroup();
        foreach (var part in document.RootElement.EnumerateArray())
        {
            var mesh = new MeshGeometry3D();
            foreach (var v in part.GetProperty("positions").EnumerateArray())
                mesh.Positions.Add(new Point3D(v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble()));
            foreach (var v in part.GetProperty("normals").EnumerateArray())
                mesh.Normals.Add(new Vector3D(v[0].GetDouble(), v[1].GetDouble(), v[2].GetDouble()));
            foreach (var i in part.GetProperty("indices").EnumerateArray()) mesh.TriangleIndices.Add(i.GetInt32());
            var color = (Color)ColorConverter.ConvertFromString(part.GetProperty("color").GetString()!);
            var material = new DiffuseMaterial(new SolidColorBrush(color));
            group.Children.Add(new GeometryModel3D(mesh, material) { BackMaterial = material });
        }
        group.Freeze();
        return group;
    }
}
