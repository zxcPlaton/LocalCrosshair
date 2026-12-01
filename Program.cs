using System;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("LocalCrosshair")]
[assembly: System.Reflection.AssemblyDescription("Offline crosshair overlay with local PNG import")]
[assembly: System.Reflection.AssemblyVersion("1.0.1.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.1.0")]

namespace LocalCrosshair
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); }
            catch (EntryPointNotFoundException) { Native.SetProcessDPIAware(); }
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            bool smoke = false;
#if TEST_BUILD
            if (args.Length == 2 && args[0] == "--self-test") return Tests.Run(args[1]);
            smoke = args.Length == 2 && args[0] == "--smoke-test";
#else
            // Production builds do not contain diagnostic screen capture or test runners.
            if (args.Length != 0)
            {
                MessageBox.Show("Эта версия запускается без аргументов. Диагностика доступна только в тестовой сборке.", "LocalCrosshair");
                return 2;
            }
#endif
            bool created;
            using (Mutex mutex = new Mutex(true, smoke ? "LocalCrosshair.Smoke.v1" : "LocalCrosshair.App.v1", out created))
            {
                if (!created)
                {
                    if (!smoke) MessageBox.Show("LocalCrosshair уже запущен. Откройте настройки через значок прицела в трее.", "LocalCrosshair");
                    return 2;
                }
                try
                {
                    string data = smoke ? Path.Combine(Path.GetTempPath(), "LocalCrosshair-smoke-" + Guid.NewGuid().ToString("N")) : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LocalCrosshair");
                    using (AppController context = new AppController(new Store(data), smoke))
                    {
                        Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                        {
                            context.ShowError("Ошибка: " + e.Exception.Message);
                        };
#if TEST_BUILD
                        if (smoke) Tests.ScheduleSmoke(context, args[1]);
#endif
                        Application.Run(context);
                    }
                    if (smoke && Directory.Exists(data)) Directory.Delete(data, true);
                    return Environment.ExitCode;
                }
                catch (Exception ex)
                {
                    if (smoke) File.WriteAllText(args[1], "FAIL startup: " + ex);
                    else MessageBox.Show("Не удалось запустить LocalCrosshair.\n\n" + ex.Message, "LocalCrosshair", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    internal sealed class AppController : ApplicationContext
    {
        internal readonly Store Store;
        internal readonly Settings Model;
        internal readonly SettingsWindow Window;
        internal readonly Overlay Overlay;
        internal readonly HotkeyWindow Hotkey;
        private Bitmap custom;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly ToolStripMenuItem toggleItem;
        private readonly System.Windows.Forms.Timer saveTimer;
        private bool exiting;
        private bool dirty;
        private bool disposed;
        internal string LastError;

        internal AppController(Store store, bool test)
        {
            Store = store; string warning; Model = store.Load(out warning);
            if (File.Exists(Store.ImagePath))
            {
                try { custom = PngLoader.Load(Store.ImagePath); }
                catch (Exception ex) { warning = "Не удалось загрузить сохранённый PNG: " + ex.Message; }
            }
            if (custom == null && Model.Shape == "Image") Model.Shape = "Cross";
            Window = new SettingsWindow(Model); MainForm = Window;
            Overlay = new Overlay(); Hotkey = new HotkeyWindow();
            menu = new ContextMenuStrip();
            menu.Items.Add("Настройки", null, delegate { Window.OpenSettings(); });
            toggleItem = new ToolStripMenuItem("Скрыть прицел", null, delegate { Toggle(); }); menu.Items.Add(toggleItem);
            menu.Items.Add(new ToolStripSeparator()); menu.Items.Add("Выход", null, delegate { Quit(); });
            tray = new NotifyIcon { Text = "LocalCrosshair", Icon = SystemIcons.Application, ContextMenuStrip = menu, Visible = !test };
            tray.DoubleClick += delegate { Window.OpenSettings(); };
            saveTimer = new System.Windows.Forms.Timer { Interval = 500 };
            saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };
            Window.Changed += ApplyAndSave;
            Window.ImportRequested += Import;
            Window.ToggleRequested += Toggle;
            Window.ExitRequested += Quit;
            Window.HotkeyChanged += RegisterHotkey;
            Window.ResetRequested += Reset;
            Window.FormClosed += delegate { Quit(); };
            Hotkey.Pressed += Toggle;
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            SystemEvents.SessionEnding += SessionEnding;
            Window.Show(); RegisterHotkey(); Apply();
            if (custom != null) Window.SetImageInfo("Локальный PNG: " + custom.Width + " × " + custom.Height);
            if (warning != null) ShowError(warning);
        }
        internal Screen SelectedScreen()
        {
            foreach (Screen screen in Screen.AllScreens) if (screen.DeviceName == Model.Monitor) return screen;
            return Screen.PrimaryScreen ?? Screen.AllScreens[0];
        }
        internal void Apply()
        {
            try
            {
                Model.Normalize();
                if (Model.Shape == "Image" && custom == null)
                {
                    Model.Shape = "Cross"; Window.Sync();
                    ShowError("Сначала загрузите свой PNG кнопкой «Загрузить PNG…».");
                }
                using (Bitmap bitmap = ReticleRenderer.Render(Model, custom))
                {
                    Point location = ReticleRenderer.Position(SelectedScreen().Bounds, bitmap.Size, Model.OffsetX, Model.OffsetY);
                    Overlay.Present(bitmap, location, Model.Opacity, Model.Enabled);
                    Window.SetPreview((Bitmap)bitmap.Clone());
                }
                Window.SetEnabledState(); toggleItem.Text = Model.Enabled ? "Скрыть прицел" : "Показать прицел";
                tray.Text = "LocalCrosshair — " + (Model.Enabled ? "включён" : "скрыт");
                if (LastError == null) Window.SetStatus("Локально • без сети • " + HotkeyWindow.Labels[Model.Hotkey], false);
            }
            catch (Exception ex)
            {
                Overlay.Hide(); ShowError("Оверлей скрыт из-за ошибки: " + ex.Message);
            }
        }
        private void ApplyAndSave()
        {
            LastError = null; Apply(); dirty = true; saveTimer.Stop(); saveTimer.Start();
        }
        internal void Toggle() { Model.Enabled = !Model.Enabled; ApplyAndSave(); }
        private void RegisterHotkey()
        {
            bool ok = Hotkey.Set(Model.Hotkey); Window.SetHotkeyStatus(ok);
        }
        private void Import()
        {
            using (OpenFileDialog dialog = new OpenFileDialog { Title = "Выберите PNG с прозрачным фоном", Filter = "PNG (*.png)|*.png", CheckFileExists = true, Multiselect = false, RestoreDirectory = true })
            {
                if (dialog.ShowDialog(Window) != DialogResult.OK) return;
                try
                {
                    Bitmap replacement = Store.ImportPng(dialog.FileName);
                    Bitmap previous = custom; custom = replacement; if (previous != null) previous.Dispose();
                    Model.Shape = "Image"; Window.Sync(); Window.SetImageInfo("Сохранён PNG: " + custom.Width + " × " + custom.Height);
                    ApplyAndSave();
                }
                catch (Exception ex)
                {
                    ShowError("PNG не загружен: " + ex.Message);
                    MessageBox.Show(Window, ex.Message, "Не удалось загрузить PNG", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
        private void Reset()
        {
            if (MessageBox.Show(Window, "Сбросить настройки? Сохранённая PNG-картинка останется.", "LocalCrosshair", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            Settings defaults = new Settings();
            foreach (System.Reflection.FieldInfo field in typeof(Settings).GetFields()) field.SetValue(Model, field.GetValue(defaults));
            Window.Sync(); RegisterHotkey(); ApplyAndSave();
        }
        private void Save()
        {
            if (!dirty) return;
            try { Store.Save(Model); dirty = false; }
            catch (Exception ex) { ShowError("Не удалось сохранить настройки: " + ex.Message); }
        }
        private void DisplayChanged(object sender, EventArgs e)
        {
            if (exiting || Window.IsDisposed || !Window.IsHandleCreated) return;
            try { Window.BeginInvoke((Action)delegate { if (!exiting) { Window.RefreshMonitors(); Apply(); } }); }
            catch (InvalidOperationException) { }
        }
        private void SessionEnding(object sender, SessionEndingEventArgs e)
        {
            if (!Window.IsDisposed && Window.IsHandleCreated)
                try { Window.Invoke((Action)Quit); } catch (InvalidOperationException) { }
        }
        internal void ShowError(string text) { LastError = text; if (!Window.IsDisposed) Window.SetStatus(text, true); }
        internal void Quit()
        {
            if (exiting) return; exiting = true;
            saveTimer.Stop(); Save(); tray.Visible = false; Overlay.Hide();
            Window.CloseForExit(); ExitThread();
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                disposed = true; SystemEvents.DisplaySettingsChanged -= DisplayChanged; SystemEvents.SessionEnding -= SessionEnding;
                saveTimer.Dispose(); Hotkey.Dispose(); tray.Visible = false; tray.Dispose(); menu.Dispose();
                Overlay.Dispose(); Window.Dispose(); if (custom != null) custom.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
