using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
namespace WinRemain;
public static class IconExtractor
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(string file, int index, IntPtr[]? large, IntPtr[]? small, uint count);
    public static string? GetPng(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path)) return null;
            bool folder = Directory.Exists(path);
            if (!folder && !File.Exists(path)) return null;
            var dir = Path.Combine(Path.GetTempPath(), "wbicons");
            Directory.CreateDirectory(dir);
            var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes((folder ? "D2:" : "F2:") + path.ToLowerInvariant())));
            var png = Path.Combine(dir, hash + ".png");
            if (File.Exists(png)) return png;
            string source = path;
            if (Path.GetExtension(path).Equals(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var target = ResolveShortcut(path);
                if (!string.IsNullOrEmpty(target) && File.Exists(target)) source = target;
            }
            Bitmap? bitmap = folder ? FolderBitmap(path)
                : Path.GetExtension(source).Equals(".ico", StringComparison.OrdinalIgnoreCase) ? new Icon(source).ToBitmap()
                : Icon.ExtractAssociatedIcon(source)?.ToBitmap();
            if (bitmap == null) return null;
            bitmap.Save(png, ImageFormat.Png);
            return png;
        }
        catch { return null; }
    }
    public static string? GetIconPng(string file, int index)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(file) || index < 0 || !File.Exists(file)) return null;
            var dir = Path.Combine(Path.GetTempPath(), "wbicons");
            Directory.CreateDirectory(dir);
            var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes("I2:" + file.ToLowerInvariant() + ":" + index)));
            var png = Path.Combine(dir, hash + ".png");
            if (File.Exists(png)) return png;
            var small = new IntPtr[1];
            if (ExtractIconEx(file, index, null, small, 1) == 0 || small[0] == IntPtr.Zero) return null;
            try
            {
                using var bitmap = Icon.FromHandle(small[0]).ToBitmap();
                bitmap.Save(png, ImageFormat.Png);
            }
            finally { DestroyIcon(small[0]); }
            return png;
        }
        catch { return null; }
    }
    private static string ResolveShortcut(string path)
    {
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return "";
            object shell = Activator.CreateInstance(type)!;
            object shortcut = type.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { path })!;
            var target = shortcut.GetType().InvokeMember("TargetPath", System.Reflection.BindingFlags.GetProperty, null, shortcut, null) as string;
            return target ?? "";
        }
        catch { return ""; }
    }
    private static Bitmap? FolderBitmap(string path)
    {
        var info = new SHFILEINFO();
        IntPtr result = SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), 0x101);
        if (result == IntPtr.Zero || info.hIcon == IntPtr.Zero) return null;
        try { return Icon.FromHandle(info.hIcon).ToBitmap(); }
        finally { DestroyIcon(info.hIcon); }
    }
}
