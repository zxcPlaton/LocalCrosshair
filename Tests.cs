using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace LocalCrosshair
{
    internal static class Tests
    {
        private static void Check(bool condition, string name, List<string> results)
        { if (!condition) throw new Exception(name); results.Add("PASS " + name); }
        private static void Reject(Action action, string name, List<string> results)
        {
            bool rejected = false; try { action(); } catch { rejected = true; }
            Check(rejected, name, results);
        }
        internal static int Run(string report)
        {
            List<string> results = new List<string>(); string temp = Path.Combine(Path.GetTempPath(), "LocalCrosshair-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp); int code = 0;
            try
            {
                Settings s = new Settings { Size = 99999, Opacity = -20, Shape = "Bad", Hotkey = 99, OffsetX = -99999 };
                s.Normalize(); Check(s.Size == 512 && s.Opacity == 5 && s.Shape == "Cross" && s.Hotkey == 2 && s.OffsetX == -8000, "settings validation and bounds", results);
                Store store = new Store(Path.Combine(temp, "data")); string warning;
                Check(store.Load(out warning).Size == 48 && warning == null, "first-run defaults", results);
                s = new Settings { Shape = "Circle", Size = 77, Monitor = "test-display", Enabled = false };
                store.Save(s); Settings loaded = store.Load(out warning);
                Check(loaded.Size == 77 && loaded.Shape == "Circle" && !loaded.Enabled && loaded.Monitor == "test-display", "settings roundtrip", results);
                s.Size = 81; store.Save(s); Check(store.Load(out warning).Size == 81 && !File.Exists(store.ConfigPath + ".tmp"), "atomic settings replacement", results);
                File.WriteAllText(store.ConfigPath, "<broken>");
                Check(store.Load(out warning).Size == 48 && warning != null, "corrupt settings fallback", results);
                File.WriteAllText(store.ConfigPath, "<!DOCTYPE Settings [<!ENTITY data SYSTEM 'file:///C:/Windows/win.ini'>]><Settings><Monitor>&data;</Monitor></Settings>");
                store.Load(out warning); Check(warning != null, "XML external entities rejected", results);
                Check(ReticleRenderer.Position(new Rectangle(-1920, -200, 1920, 1080), new Size(60, 60), 0, 0) == new Point(-990, 310), "negative monitor coordinates", results);
                Check(ReticleRenderer.Position(new Rectangle(0, 0, 2560, 1440), new Size(60, 60), 15, -20) == new Point(1265, 670), "full screen centering and pixel offsets", results);
                Check(ReticleRenderer.Position(new Rectangle(0, 0, 100, 100), new Size(20, 20), 8000, -8000) == new Point(89, -10), "off-screen offset clamping", results);
                foreach (string shape in new string[] { "Cross", "Circle", "Dot" })
                {
                    s = new Settings { Shape = shape };
                    using (Bitmap bitmap = ReticleRenderer.Render(s, null))
                    {
                        Check(bitmap.PixelFormat == PixelFormat.Format32bppPArgb, shape + " premultiplied alpha", results);
                        Check(bitmap.GetPixel(0, 0).A == 0 && bitmap.GetPixel(bitmap.Width / 2, bitmap.Height / 2).A > 0, shape + " transparent edges and center", results);
                    }
                }
                s = new Settings { Gap = 80, Size = 8, Thickness = 20 };
                using (Bitmap tiny = ReticleRenderer.Render(s, null)) Check(tiny.Width == 20, "extreme shape parameters", results);
                s = new Settings { Shape = "Circle", Size = 8, Thickness = 20, CenterDot = false };
                using (Bitmap tiny = ReticleRenderer.Render(s, null))
                    Check(tiny.GetPixel(tiny.Width / 2, 6).A > 0, "Circle stroke larger than size renders safely", results);
                s = new Settings { Gap = 0, Outline = false, CenterDot = true };
                using (Bitmap solid = ReticleRenderer.Render(s, null))
                    Check(solid.GetPixel(solid.Width / 2, solid.Height / 2).A == 255, "overlapping cross and center dot form a solid union", results);
                string image = Path.Combine(temp, "sample.png");
                using (Bitmap png = new Bitmap(20, 10, PixelFormat.Format32bppArgb))
                { png.SetPixel(10, 5, Color.FromArgb(128, 255, 50, 10)); png.Save(image, ImageFormat.Png); }
                using (Bitmap imported = store.ImportPng(image))
                {
                    Check(imported.Width == 20 && imported.Height == 10 && imported.GetPixel(10, 5).A == 128, "PNG import preserves dimensions and alpha", results);
                    File.Delete(image); Check(!File.Exists(image), "source PNG is not locked", results);
                    using (Bitmap reticle = ReticleRenderer.Render(new Settings { Shape = "Image", Size = 48 }, imported))
                        Check(reticle.GetPixel(0, 0).A == 0, "PNG renderer keeps transparent border", results);
                }
                using (Bitmap persisted = PngLoader.Load(store.ImagePath)) Check(persisted.Width == 20, "normalized image survives deleted source", results);
                using (Bitmap again = store.ImportPng(store.ImagePath)) Check(again.Width == 20, "reimport own PNG safely", results);
                string invalid = Path.Combine(temp, "bad.png"); File.WriteAllText(invalid, "<svg onload='bad'>this is not a PNG</svg>");
                Reject(delegate { using (Bitmap b = PngLoader.Load(invalid)) { } }, "SVG renamed to PNG rejected", results);
                byte[] bytes = File.ReadAllBytes(store.ImagePath); bytes[16] = 0x7F; File.WriteAllBytes(invalid, bytes);
                Reject(delegate { using (Bitmap b = PngLoader.Load(invalid)) { } }, "huge dimensions rejected before decoding", results);
                using (FileStream f = File.Create(invalid)) f.SetLength(PngLoader.MaxBytes + 1L);
                Reject(delegate { using (Bitmap b = PngLoader.Load(invalid)) { } }, "oversized file rejected", results);
                bytes = File.ReadAllBytes(store.ImagePath); Array.Resize(ref bytes, 35); File.WriteAllBytes(invalid, bytes);
                Reject(delegate { using (Bitmap b = PngLoader.Load(invalid)) { } }, "truncated PNG rejected", results);
                string previousPng = Convert.ToBase64String(File.ReadAllBytes(store.ImagePath));
                Reject(delegate { using (Bitmap b = store.ImportPng(invalid)) { } }, "Store rejects invalid PNG import", results);
                Check(Convert.ToBase64String(File.ReadAllBytes(store.ImagePath)) == previousPng && !File.Exists(store.ImagePath + ".tmp"), "invalid import leaves previous PNG intact", results);
                results.Add("ALL SELF TESTS PASSED");
            }
            catch (Exception ex) { results.Add("FAIL " + ex); code = 1; }
            finally { try { Directory.Delete(temp, true); } catch (Exception ex) { results.Add("FAIL cleanup: " + ex.Message); code = 1; } }
            File.WriteAllLines(report, results.ToArray()); return code;
        }
        private static Control FindByText(Control parent, string text)
        {
            foreach (Control child in parent.Controls)
            {
                if (child.Text == text) return child;
                Control found = FindByText(child, text); if (found != null) return found;
            }
            return null;
        }
        private static bool Near(Color actual, Color expected)
        { return Math.Abs(actual.R - expected.R) <= 3 && Math.Abs(actual.G - expected.G) <= 3 && Math.Abs(actual.B - expected.B) <= 3; }
        private static Color Composite(Color background, Color foreground, int alpha)
        {
            return Color.FromArgb((foreground.R * alpha + background.R * (255 - alpha)) / 255,
                (foreground.G * alpha + background.G * (255 - alpha)) / 255,
                (foreground.B * alpha + background.B * (255 - alpha)) / 255);
        }
        private static void CheckOverlayAlpha(AppController app, List<string> results)
        {
            Color background = Color.FromArgb(24, 48, 72), foreground = Color.FromArgb(220, 100, 40);
            Rectangle screen = app.SelectedScreen().Bounds;
            Point origin = new Point(screen.Left + screen.Width / 2 - 45, screen.Top + screen.Height / 2 - 15);
            using (Form swatch = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false,
                StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(origin.X - 20, origin.Y - 20, 130, 70), BackColor = background, TopMost = true })
            using (Bitmap sprite = new Bitmap(90, 30, PixelFormat.Format32bppPArgb))
            using (Bitmap capture = new Bitmap(90, 30))
            {
                using (Graphics g = Graphics.FromImage(sprite))
                using (Brush opaque = new SolidBrush(foreground))
                using (Brush half = new SolidBrush(Color.FromArgb(128, foreground)))
                { g.Clear(Color.Transparent); g.FillRectangle(opaque, 0, 0, 30, 30); g.FillRectangle(half, 30, 0, 30, 30); }
                try
                {
                    swatch.Show(app.Window);
                    app.Overlay.Present(sprite, origin, 100, true);
                    Application.DoEvents(); System.Threading.Thread.Sleep(150);
                    using (Graphics g = Graphics.FromImage(capture)) g.CopyFromScreen(origin, Point.Empty, capture.Size);
                    Check(Near(capture.GetPixel(15, 15), foreground), "layered window opaque pixel composition", results);
                    Check(Near(capture.GetPixel(45, 15), Composite(background, foreground, 128)), "layered window premultiplied half-alpha composition", results);
                    Check(Near(capture.GetPixel(75, 15), background), "layered window transparent pixel composition", results);
                    app.Overlay.Present(sprite, origin, 50, true);
                    Application.DoEvents(); System.Threading.Thread.Sleep(150);
                    using (Graphics g = Graphics.FromImage(capture)) g.CopyFromScreen(origin, Point.Empty, capture.Size);
                    Check(Near(capture.GetPixel(15, 15), Composite(background, foreground, 127)) &&
                        Near(capture.GetPixel(45, 15), Composite(background, foreground, 128 * 127 / 255)), "global opacity multiplies PNG alpha once", results);
                }
                finally { swatch.Close(); app.Apply(); }
            }
        }
        internal static void ScheduleSmoke(AppController app, string report)
        {
            System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 900 };
            timer.Tick += delegate
            {
                timer.Stop(); List<string> results = new List<string>();
                try
                {
                    Check(app.Window.Visible && app.Overlay.Visible, "settings and overlay shown", results);
                    Check(app.LastError == null, "no startup renderer error", results);
                    int style = Native.GetWindowLong(app.Overlay.Handle, -20);
                    int expected = Native.Layered | Native.Transparent | Native.NoActivate | Native.ToolWindow;
                    Check((style & expected) == expected, "layered click-through no-activate toolwindow styles", results);
                    Check(Native.SendMessage(app.Overlay.Handle, 0x84, IntPtr.Zero, IntPtr.Zero).ToInt32() == -1, "HTTRANSPARENT hit test", results);
                    Check(Native.SendMessage(app.Overlay.Handle, 0x21, IntPtr.Zero, IntPtr.Zero).ToInt32() == 3, "MA_NOACTIVATE", results);
                    app.Window.Activate(); IntPtr foreground = Native.GetForegroundWindow();
                    app.Toggle(); Check(!app.Overlay.Visible, "toggle hides overlay", results);
                    app.Toggle(); Check(app.Overlay.Visible, "toggle shows overlay", results);
                    Check(Native.GetForegroundWindow() == foreground, "show/hide preserves foreground window", results);
                    Rectangle bounds = app.SelectedScreen().Bounds;
                    Point center = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
                    Check(Native.WindowFromPoint(new Native.Point(center.X, center.Y)) != app.Overlay.Handle, "visible center does not intercept WindowFromPoint", results);
                    if (app.Hotkey.Registered)
                    {
                        using (HotkeyWindow conflict = new HotkeyWindow()) Check(!conflict.Set(app.Model.Hotkey), "hotkey conflict detected", results);
                        bool before = app.Model.Enabled;
                        Native.SendMessage(app.Hotkey.Handle, 0x312, new IntPtr(1), IntPtr.Zero);
                        Check(app.Model.Enabled != before, "WM_HOTKEY dispatch toggles visibility", results);
                        app.Toggle();
                    }
                    else results.Add("SKIP global hotkey already occupied by another app; UI warning active");
                    CheckOverlayAlpha(app, results);
                    string duplicateReport = Path.Combine(app.Store.DirectoryPath, "duplicate.txt");
                    using (Process duplicate = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "--smoke-test \"" + duplicateReport + "\"") { UseShellExecute = false }))
                    {
                        if (!duplicate.WaitForExit(10000)) throw new Exception("duplicate instance did not exit within 10 seconds");
                        Check(duplicate.ExitCode == 2 && !File.Exists(duplicateReport), "single-instance mutex rejects a second smoke process", results);
                    }
                    app.Model.Monitor = "missing-monitor";
                    Check(app.SelectedScreen().Primary, "missing monitor falls back to primary", results);
                    app.Model.Monitor = "";
                    int start = Native.GetGuiResources(Process.GetCurrentProcess().Handle, 0);
                    for (int i = 0; i < 200; i++)
                    { app.Model.Size = 16 + i % 96; app.Apply(); if (app.LastError != null) throw new Exception(app.LastError); }
                    int end = Native.GetGuiResources(Process.GetCurrentProcess().Handle, 0);
                    Check(end - start <= 5, "200 redraws bounded GDI handles (delta=" + (end - start) + ")", results);
                    app.Model.Size = 48; app.Window.Sync(); app.Apply();
                    app.Window.Refresh(); Application.DoEvents();
                    using (Bitmap capture = new Bitmap(app.Window.Width, app.Window.Height))
                    {
                        using (Graphics g = Graphics.FromImage(capture)) g.CopyFromScreen(app.Window.Location, Point.Empty, capture.Size);
                        capture.Save(Path.ChangeExtension(report, ".png"), ImageFormat.Png);
                    }
                    app.Window.Size = app.Window.MinimumSize;
                    Control reset = FindByText(app.Window, "Сбросить настройки");
                    if (reset == null) throw new Exception("reset control missing");
                    Panel scroll = reset.Parent.Parent as Panel;
                    if (scroll == null || !scroll.AutoScroll) throw new Exception("settings scroll panel missing");
                    scroll.AutoScrollPosition = new Point(0, scroll.DisplayRectangle.Height);
                    app.Window.Refresh(); Application.DoEvents();
                    Check(scroll.RectangleToScreen(scroll.ClientRectangle).Contains(reset.RectangleToScreen(reset.ClientRectangle)), "bottom settings reachable at minimum window size", results);
                    using (Bitmap capture = new Bitmap(app.Window.Width, app.Window.Height))
                    {
                        using (Graphics g = Graphics.FromImage(capture)) g.CopyFromScreen(app.Window.Location, Point.Empty, capture.Size);
                        capture.Save(Path.Combine(Path.GetDirectoryName(report), Path.GetFileNameWithoutExtension(report) + "-minimum.png"), ImageFormat.Png);
                    }
                    app.Window.Close(); Check(!app.Window.IsDisposed && !app.Window.Visible, "window close hides to tray rather than exiting", results);
                    app.Window.OpenSettings(); Check(app.Window.Visible, "settings can reopen", results);
                    results.Add("ALL SMOKE CHECKS PASSED");
                }
                catch (Exception ex) { results.Add("FAIL " + ex); Environment.ExitCode = 1; }
                finally { File.WriteAllLines(report, results.ToArray()); timer.Dispose(); app.Quit(); }
            };
            timer.Start();
        }
    }
}
