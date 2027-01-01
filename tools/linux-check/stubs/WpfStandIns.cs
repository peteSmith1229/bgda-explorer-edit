// Stand-ins for the few WPF types the non-WPF part of JetBlackEngineLib touches, so that part can be
// built and tested on Linux, where WPF doesn't exist (tools/linux-check/we_linux.py). Never part of the real build.
// When a library file starts using another WPF member, add the least that makes it compile here - or, if the file
// really is WPF code, list it in wpf-only.txt instead.
namespace System.Windows.Media.Media3D
{
    public struct Vector3D
    {
        public double X { get; set; } public double Y { get; set; } public double Z { get; set; }
        public Vector3D(double x, double y, double z) { X = x; Y = y; Z = z; }
        public static Vector3D operator +(Vector3D a, Vector3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        public static Vector3D operator /(Vector3D a, double d) => new(a.X / d, a.Y / d, a.Z / d);
    }
    public struct Point3D { public double X { get; set; } public double Y { get; set; } public double Z { get; set; }
        public Point3D(double x, double y, double z) { X = x; Y = y; Z = z; } }
    public struct Rect3D
    {
        public double X { get; set; } public double Y { get; set; } public double Z { get; set; }
        public double SizeX { get; set; } public double SizeY { get; set; } public double SizeZ { get; set; }
        public Rect3D(double x, double y, double z, double sx, double sy, double sz) { X = x; Y = y; Z = z; SizeX = sx; SizeY = sy; SizeZ = sz; }
        public static Rect3D Empty { get; } = new(double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity, double.NegativeInfinity, double.NegativeInfinity, double.NegativeInfinity);
        public bool IsEmpty => SizeX < 0;
    }
}
namespace System.Windows { public struct Int32Rect { public int X, Y, Width, Height; public Int32Rect(int x, int y, int w, int h) { X = x; Y = y; Width = w; Height = h; } } }
namespace System.Windows.Media { public struct PixelFormat { } public static class PixelFormats { public static PixelFormat Bgra32 => default; } }
namespace System.Windows.Media.Imaging
{
    public class WriteableBitmap
    {
        public int PixelWidth { get; } public int PixelHeight { get; } public int[] Pixels { get; private set; } = Array.Empty<int>();
        public bool IsFrozen { get; private set; } public bool CanFreeze => true; public void Freeze() => IsFrozen = true;
        public WriteableBitmap(int w, int h, double dx, double dy, System.Windows.Media.PixelFormat f, object? palette) { if (w <= 0 || h <= 0) throw new ArgumentOutOfRangeException(); PixelWidth = w; PixelHeight = h; }
        public void WritePixels(System.Windows.Int32Rect r, Array pixels, int stride, int offset) { if (stride != r.Width * 4 || pixels.Length < r.Width * r.Height) throw new ArgumentException(); Pixels = (int[])pixels; }
    }
}
