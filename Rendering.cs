using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LocalCrosshair
{
    public static class ReticleRenderer
    {
        public static Bitmap Render(Settings s, Image custom)
        {
            int side = s.Size + 12;
            Bitmap bitmap = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(bitmap))
                {
                    g.Clear(Color.Transparent); g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float center = side / 2f;
                    if (s.Shape == "Image" && custom != null)
                    {
                        float scale = Math.Min((float)s.Size / custom.Width, (float)s.Size / custom.Height);
                        float w = custom.Width * scale, h = custom.Height * scale;
                        using (ImageAttributes attributes = new ImageAttributes())
                        {
                            attributes.SetWrapMode(WrapMode.TileFlipXY);
                            g.DrawImage(custom, Rectangle.Round(new RectangleF(center - w / 2, center - h / 2, w, h)), 0, 0, custom.Width, custom.Height, GraphicsUnit.Pixel, attributes);
                        }
                    }
                    else
                    {
                        Color color = Color.FromArgb(s.ColorArgb);
                        float half = s.Size / 2f;
                        using (GraphicsPath path = new GraphicsPath(FillMode.Winding))
                        {
                            if (s.Shape == "Dot") path.AddEllipse(6, 6, s.Size, s.Size);
                            else if (s.Shape == "Circle")
                            {
                                float stroke = Math.Min(s.Thickness, s.Size - 1);
                                using (Pen outline = new Pen(Color.FromArgb(230, 10, 12, 18), stroke + 2))
                                using (Pen pen = new Pen(color, stroke))
                                {
                                    float radius = half - stroke / 2f;
                                    RectangleF circle = new RectangleF(center - radius, center - radius, radius * 2, radius * 2);
                                    if (s.Outline) g.DrawEllipse(outline, circle);
                                    g.DrawEllipse(pen, circle);
                                }
                            }
                            else
                            {
                                float gap = Math.Min(s.Gap, half - 1), t = Math.Min(s.Thickness, s.Size);
                                path.AddRectangle(new RectangleF(center - t / 2, center - half, t, half - gap));
                                path.AddRectangle(new RectangleF(center - t / 2, center + gap, t, half - gap));
                                path.AddRectangle(new RectangleF(center - half, center - t / 2, half - gap, t));
                                path.AddRectangle(new RectangleF(center + gap, center - t / 2, half - gap, t));
                            }
                            if (s.CenterDot && s.Shape != "Dot")
                            {
                                float d = Math.Min(s.Size, Math.Max(2, s.Thickness));
                                path.AddEllipse(center - d / 2, center - d / 2, d, d);
                            }
                            if (path.PointCount > 0)
                            {
                                if (s.Outline) using (Pen p = new Pen(Color.FromArgb(230, 10, 12, 18), 2)) { p.LineJoin = LineJoin.Round; g.DrawPath(p, path); }
                                using (Brush brush = new SolidBrush(color)) g.FillPath(brush, path);
                            }
                        }
                    }
                }
                return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
        }
        public static Point Position(Rectangle screen, Size image, int x, int y)
        {
            // Explicit physical-pixel sizing; no DIP conversion or working-area offset.
            int cx = screen.Left + screen.Width / 2 + x;
            int cy = screen.Top + screen.Height / 2 + y;
            cx = Settings.Clamp(cx, screen.Left, screen.Right - 1);
            cy = Settings.Clamp(cy, screen.Top, screen.Bottom - 1);
            return new Point(cx - image.Width / 2, cy - image.Height / 2);
        }
    }

    internal static class Native
    {
        internal const int Layered = 0x80000, Transparent = 0x20, NoActivate = 0x8000000, ToolWindow = 0x80;
        [StructLayout(LayoutKind.Sequential)] internal struct Point { internal int X, Y; internal Point(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] internal struct Size { internal int Width, Height; internal Size(int w, int h) { Width = w; Height = h; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] internal struct Blend { internal byte Op, Flags, Alpha, Format; }
        [DllImport("user32.dll", SetLastError = true)] internal static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] internal static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)] internal static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] internal static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] internal static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dc, ref Point dst, ref Size size, IntPtr srcDc, ref Point src, int key, ref Blend blend, int flags);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] internal static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] internal static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] internal static extern int GetGuiResources(IntPtr process, int flags);
        [DllImport("user32.dll")] internal static extern IntPtr WindowFromPoint(Point point);
        [DllImport("user32.dll")] internal static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] internal static extern bool SetProcessDPIAware();
    }

    internal sealed class Overlay : Form
    {
        internal Overlay()
        {
            Text = "LocalCrosshair Overlay"; FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None; Size = new Size(1, 1);
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= Native.Layered | Native.Transparent | Native.NoActivate | Native.ToolWindow; return p; }
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x21) { message.Result = new IntPtr(3); return; } // MA_NOACTIVATE
            if (message.Msg == 0x84) { message.Result = new IntPtr(-1); return; } // HTTRANSPARENT
            if (message.Msg == 0x2E0) { message.Result = IntPtr.Zero; return; } // pixels stay pixels across DPI
            base.WndProc(ref message);
        }
        internal void Present(Bitmap image, Point location, int opacity, bool visible)
        {
            if (!visible) { Hide(); return; }
            IntPtr screenDc = IntPtr.Zero, memoryDc = IntPtr.Zero, hBitmap = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                screenDc = Native.GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) throw new Win32Exception();
                memoryDc = Native.CreateCompatibleDC(screenDc);
                if (memoryDc == IntPtr.Zero) throw new Win32Exception();
                hBitmap = image.GetHbitmap(Color.FromArgb(0));
                old = Native.SelectObject(memoryDc, hBitmap);
                if (old == IntPtr.Zero || old == new IntPtr(-1)) throw new Win32Exception();
                Native.Point dst = new Native.Point(location.X, location.Y), src = new Native.Point(0, 0);
                Native.Size size = new Native.Size(image.Width, image.Height);
                Native.Blend blend = new Native.Blend { Op = 0, Flags = 0, Alpha = (byte)(opacity * 255 / 100), Format = 1 };
                if (!Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memoryDc, ref src, 0, ref blend, 2))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                if (!Visible) Show();
                if (!Native.SetWindowPos(Handle, new IntPtr(-1), location.X, location.Y, image.Width, image.Height, 0x10 | 0x40))
                    throw new Win32Exception(Marshal.GetLastWin32Error());
            }
            finally
            {
                if (old != IntPtr.Zero && old != new IntPtr(-1)) Native.SelectObject(memoryDc, old);
                if (hBitmap != IntPtr.Zero) Native.DeleteObject(hBitmap);
                if (memoryDc != IntPtr.Zero) Native.DeleteDC(memoryDc);
                if (screenDc != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screenDc);
            }
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        internal static readonly string[] Labels = { "Ctrl + Alt + F8", "Ctrl + Shift + F8", "Ctrl + Alt + F9" };
        internal event Action Pressed;
        internal bool Registered { get; private set; }
        internal HotkeyWindow() { CreateHandle(new CreateParams { Caption = "LocalCrosshair Hotkey", Parent = new IntPtr(-3) }); }
        internal bool Set(int choice)
        {
            Native.UnregisterHotKey(Handle, 1);
            uint mods = (uint)(choice == 1 ? 2 | 4 : 2 | 1) | 0x4000;
            Registered = Native.RegisterHotKey(Handle, 1, mods, (uint)(choice == 2 ? Keys.F9 : Keys.F8));
            return Registered;
        }
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x312 && message.WParam.ToInt32() == 1) { if (Pressed != null) Pressed(); }
            base.WndProc(ref message);
        }
        public void Dispose() { Native.UnregisterHotKey(Handle, 1); DestroyHandle(); }
    }
}
