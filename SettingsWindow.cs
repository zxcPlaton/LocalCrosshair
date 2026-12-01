using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LocalCrosshair
{
    internal sealed class PreviewPanel : Panel
    {
        internal Bitmap Image;
        internal int Alpha = 100;
        internal PreviewPanel() { DoubleBuffered = true; BackColor = Color.FromArgb(17, 22, 32); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); Graphics g = e.Graphics;
            using (Pen grid = new Pen(Color.FromArgb(30, 39, 53)))
            {
                for (int x = Width / 2 % 28; x < Width; x += 28) g.DrawLine(grid, x, 0, x, Height);
                for (int y = Height / 2 % 28; y < Height; y += 28) g.DrawLine(grid, 0, y, Width, y);
            }
            using (Pen p = new Pen(Color.FromArgb(58, 73, 91)))
            { p.DashStyle = DashStyle.Dash; g.DrawLine(p, Width / 2, 0, Width / 2, Height); g.DrawLine(p, 0, Height / 2, Width, Height / 2); }
            if (Image != null)
            {
                float scale = Math.Min(1f, Math.Min((Width - 30f) / Image.Width, (Height - 30f) / Image.Height));
                int w = (int)(Image.Width * scale), h = (int)(Image.Height * scale);
                using (ImageAttributes attrs = new ImageAttributes())
                {
                    ColorMatrix matrix = new ColorMatrix(); matrix.Matrix33 = Alpha / 100f;
                    attrs.SetColorMatrix(matrix);
                    g.DrawImage(Image, new Rectangle((Width - w) / 2, (Height - h) / 2, w, h), 0, 0, Image.Width, Image.Height, GraphicsUnit.Pixel, attrs);
                }
            }
        }
    }

    internal sealed class SettingsWindow : Form
    {
        private static readonly Color Bg = Color.FromArgb(20, 25, 35), Card = Color.FromArgb(29, 36, 49), Ink = Color.FromArgb(230, 237, 247), Muted = Color.FromArgb(155, 172, 193), Accent = Color.FromArgb(95, 240, 179);
        private readonly Settings settings;
        private bool loading;
        private bool allowClose;
        private readonly ComboBox shapes = new ComboBox(), monitors = new ComboBox(), hotkeys = new ComboBox();
        private readonly NumericUpDown size = new NumericUpDown(), thickness = new NumericUpDown(), gap = new NumericUpDown(), opacity = new NumericUpDown(), offsetX = new NumericUpDown(), offsetY = new NumericUpDown();
        private readonly CheckBox outline = new CheckBox(), dot = new CheckBox();
        private readonly Button color = new Button(), toggle = new Button();
        private readonly Label status = new Label(), hotkeyStatus = new Label(), imageLabel = new Label();
        private readonly PreviewPanel preview = new PreviewPanel();
        internal event Action Changed;
        internal event Action ImportRequested;
        internal event Action ToggleRequested;
        internal event Action HotkeyChanged;
        internal event Action ExitRequested;
        internal event Action ResetRequested;

        internal SettingsWindow(Settings model)
        {
            settings = model; Text = "LocalCrosshair — настройки"; Icon = SystemIcons.Application;
            Font = new Font("Segoe UI", 10f); BackColor = Bg; ForeColor = Ink;
            AutoScaleMode = AutoScaleMode.Dpi; ClientSize = new Size(880, 700);
            MinimumSize = new Size(820, 640); StartPosition = FormStartPosition.CenterScreen;
            TableLayoutPanel root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 2, RowCount = 3 };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46)); root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80)); root.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); root.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
            Controls.Add(root);
            Panel title = new Panel { Dock = DockStyle.Fill };
            title.Controls.Add(new Label { Text = "LOCAL CROSSHAIR", Font = new Font("Segoe UI", 21f, FontStyle.Bold), ForeColor = Ink, AutoSize = true, Location = new Point(0, 0) });
            title.Controls.Add(new Label { Text = "Твой прицел. Твоя картинка. Никаких облаков.", AutoSize = true, ForeColor = Muted, Location = new Point(2, 44) });
            root.Controls.Add(title, 0, 0); root.SetColumnSpan(title, 2);

            TableLayoutPanel left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, Margin = new Padding(0, 0, 20, 0) };
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 30)); left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 24)); left.RowStyles.Add(new RowStyle(SizeType.Absolute, 53));
            left.RowStyles.Add(new RowStyle(SizeType.Absolute, 58)); left.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            root.Controls.Add(left, 0, 1);
            left.Controls.Add(new Label { Text = "ПРЕДПРОСМОТР", ForeColor = Muted, Dock = DockStyle.Fill }, 0, 0);
            preview.Dock = DockStyle.Fill; left.Controls.Add(preview, 0, 1);
            left.Controls.Add(new Label { Text = "Крупные прицелы в превью уменьшены", Font = new Font("Segoe UI", 8f), ForeColor = Muted, Dock = DockStyle.Fill }, 0, 2);
            StyleButton(toggle, true); toggle.Dock = DockStyle.Fill; toggle.Click += delegate { if (ToggleRequested != null) ToggleRequested(); }; left.Controls.Add(toggle, 0, 3);
            Button hide = MakeButton("Свернуть в трей", delegate { Hide(); }); hide.Dock = DockStyle.Fill; left.Controls.Add(hide, 0, 4);
            left.Controls.Add(new Label { Text = "Размеры — физические px.\nКлики проходят сквозь прицел.\nДля игр: окно или «без рамки».\nКрестик окна сворачивает в трей.", ForeColor = Muted, Dock = DockStyle.Fill, Font = new Font("Segoe UI", 9f) }, 0, 5);

            Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Card, Padding = new Padding(14) };
            root.Controls.Add(scroll, 1, 1);
            TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, BackColor = Card };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47)); table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53)); scroll.Controls.Add(table);
            shapes.Items.AddRange(new object[] { "Крест", "Точка", "Круг", "Свой PNG" }); ConfigureCombo(shapes); AddRow(table, "Форма", shapes, 38);
            Button import = MakeButton("Загрузить PNG…", delegate { if (ImportRequested != null) ImportRequested(); }); AddRow(table, "Своя картинка", import, 38);
            imageLabel.Text = "PNG до 8 МБ / 2048 × 2048"; imageLabel.ForeColor = Muted; imageLabel.Font = new Font("Segoe UI", 8f); imageLabel.AutoEllipsis = true; AddWide(table, imageLabel, 25);
            ConfigureNumber(size, 8, 512); AddRow(table, "Размер, px", size, 37);
            ConfigureNumber(thickness, 1, 20); AddRow(table, "Толщина, px", thickness, 37);
            ConfigureNumber(gap, 0, 80); AddRow(table, "Зазор, px", gap, 37);
            ConfigureNumber(opacity, 5, 100); AddRow(table, "Непрозрачность, %", opacity, 37);
            StyleButton(color, false); color.Text = "Выбрать цвет"; color.Click += ChooseColor; AddRow(table, "Цвет фигур", color, 38);
            outline.Text = "Тёмная обводка"; outline.AutoSize = true; outline.ForeColor = Ink;
            dot.Text = "Точка в центре"; dot.AutoSize = true; dot.ForeColor = Ink;
            AddWide(table, outline, 29); AddWide(table, dot, 29);
            ConfigureCombo(monitors); AddRow(table, "Монитор", monitors, 38);
            ConfigureNumber(offsetX, -8000, 8000); AddRow(table, "Смещение X, px", offsetX, 37);
            ConfigureNumber(offsetY, -8000, 8000); AddRow(table, "Смещение Y, px", offsetY, 37);
            Button center = MakeButton("Вернуть в центр", delegate { settings.OffsetX = 0; settings.OffsetY = 0; Sync(); FireChanged(); }); AddWide(table, center, 38);
            ConfigureCombo(hotkeys); hotkeys.Items.AddRange(HotkeyWindow.Labels); AddRow(table, "Показать / скрыть", hotkeys, 38);
            hotkeyStatus.Font = new Font("Segoe UI", 8f); hotkeyStatus.AutoEllipsis = true; hotkeyStatus.ForeColor = Muted; AddWide(table, hotkeyStatus, 35);
            Button reset = MakeButton("Сбросить настройки", delegate { if (ResetRequested != null) ResetRequested(); }); AddWide(table, reset, 38);

            Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 12, 0, 0) };
            root.Controls.Add(footer, 0, 2); root.SetColumnSpan(footer, 2);
            Button exit = MakeButton("Выход", delegate { if (ExitRequested != null) ExitRequested(); }); exit.Dock = DockStyle.Right; exit.Width = 105; footer.Controls.Add(exit);
            status.Dock = DockStyle.Fill; status.ForeColor = Muted; status.Font = new Font("Segoe UI", 9f); status.AutoEllipsis = true; footer.Controls.Add(status); status.BringToFront();
            shapes.SelectedIndexChanged += delegate
            {
                if (loading) return; settings.Shape = new string[] { "Cross", "Dot", "Circle", "Image" }[shapes.SelectedIndex];
                EnableShapeControls(); FireChanged();
            };
            size.ValueChanged += delegate { if (!loading) { settings.Size = (int)size.Value; FireChanged(); } };
            thickness.ValueChanged += delegate { if (!loading) { settings.Thickness = (int)thickness.Value; FireChanged(); } };
            gap.ValueChanged += delegate { if (!loading) { settings.Gap = (int)gap.Value; FireChanged(); } };
            opacity.ValueChanged += delegate { if (!loading) { settings.Opacity = (int)opacity.Value; FireChanged(); } };
            offsetX.ValueChanged += delegate { if (!loading) { settings.OffsetX = (int)offsetX.Value; FireChanged(); } };
            offsetY.ValueChanged += delegate { if (!loading) { settings.OffsetY = (int)offsetY.Value; FireChanged(); } };
            outline.CheckedChanged += delegate { if (!loading) { settings.Outline = outline.Checked; FireChanged(); } };
            dot.CheckedChanged += delegate { if (!loading) { settings.CenterDot = dot.Checked; FireChanged(); } };
            monitors.SelectedIndexChanged += delegate
            {
                if (loading || monitors.SelectedIndex < 0) return;
                settings.Monitor = ((MonitorChoice)monitors.SelectedItem).Device; FireChanged();
            };
            hotkeys.SelectedIndexChanged += delegate
            {
                if (loading || hotkeys.SelectedIndex < 0) return;
                settings.Hotkey = hotkeys.SelectedIndex; if (HotkeyChanged != null) HotkeyChanged(); FireChanged();
            };
            Sync();
        }
        private sealed class MonitorChoice
        {
            internal string Device, Label;
            public override string ToString() { return Label; }
        }
        internal void RefreshMonitors()
        {
            bool previous = loading; loading = true;
            monitors.Items.Clear(); int selected = -1, primary = 0, index = 0;
            foreach (Screen screen in Screen.AllScreens)
            {
                monitors.Items.Add(new MonitorChoice { Device = screen.DeviceName, Label = (index + 1) + ": " + screen.Bounds.Width + " × " + screen.Bounds.Height + (screen.Primary ? " (осн.)" : "") });
                if (screen.Primary) primary = index;
                if (screen.DeviceName == settings.Monitor) selected = index;
                index++;
            }
            monitors.SelectedIndex = selected >= 0 ? selected : primary; loading = previous;
        }
        internal void Sync()
        {
            loading = true;
            shapes.SelectedIndex = Array.IndexOf(new string[] { "Cross", "Dot", "Circle", "Image" }, settings.Shape);
            size.Value = settings.Size; thickness.Value = settings.Thickness; gap.Value = settings.Gap; opacity.Value = settings.Opacity;
            offsetX.Value = settings.OffsetX; offsetY.Value = settings.OffsetY; outline.Checked = settings.Outline; dot.Checked = settings.CenterDot;
            color.BackColor = Color.FromArgb(settings.ColorArgb); color.ForeColor = color.BackColor.GetBrightness() > 0.5 ? Color.Black : Color.White;
            hotkeys.SelectedIndex = settings.Hotkey; RefreshMonitors(); EnableShapeControls(); SetEnabledState(); loading = false;
        }
        private void EnableShapeControls()
        {
            bool builtin = settings.Shape != "Image";
            thickness.Enabled = builtin && settings.Shape != "Dot"; gap.Enabled = settings.Shape == "Cross";
            color.Enabled = builtin; outline.Enabled = builtin; dot.Enabled = builtin && settings.Shape != "Dot";
        }
        internal void SetEnabledState() { toggle.Text = settings.Enabled ? "●  Прицел включён — скрыть" : "○  Прицел скрыт — показать"; }
        internal void SetPreview(Bitmap bitmap)
        {
            Bitmap old = preview.Image; preview.Image = bitmap; preview.Alpha = settings.Opacity; preview.Invalidate();
            if (old != null) old.Dispose();
        }
        internal void SetImageInfo(string text) { imageLabel.Text = text; }
        internal void SetStatus(string text, bool error) { status.Text = text; status.ForeColor = error ? Color.FromArgb(255, 172, 140) : Muted; }
        internal void SetHotkeyStatus(bool ok) { hotkeyStatus.Text = ok ? "Комбинация зарегистрирована" : "Комбинация занята. Выберите другую; трей работает."; hotkeyStatus.ForeColor = ok ? Accent : Color.FromArgb(255, 172, 140); }
        internal void OpenSettings() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); }
        internal void CloseForExit() { allowClose = true; Close(); }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!allowClose && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            base.OnFormClosing(e);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && preview.Image != null) { preview.Image.Dispose(); preview.Image = null; }
            base.Dispose(disposing);
        }
        private void FireChanged() { if (!loading && Changed != null) Changed(); }
        private void ChooseColor(object sender, EventArgs e)
        {
            using (ColorDialog dialog = new ColorDialog { Color = Color.FromArgb(settings.ColorArgb), FullOpen = true })
                if (dialog.ShowDialog(this) == DialogResult.OK) { settings.ColorArgb = dialog.Color.ToArgb(); Sync(); FireChanged(); }
        }
        private static void ConfigureCombo(ComboBox combo)
        { combo.DropDownStyle = ComboBoxStyle.DropDownList; combo.FlatStyle = FlatStyle.Flat; combo.BackColor = Bg; combo.ForeColor = Ink; combo.Dock = DockStyle.Fill; }
        private static void ConfigureNumber(NumericUpDown control, int min, int max)
        { control.Minimum = min; control.Maximum = max; control.BackColor = Bg; control.ForeColor = Ink; control.BorderStyle = BorderStyle.FixedSingle; control.Dock = DockStyle.Fill; }
        private static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderSize = 0; button.BackColor = primary ? Accent : Color.FromArgb(43, 54, 72);
            button.ForeColor = primary ? Bg : Ink; button.Cursor = Cursors.Hand; button.Dock = DockStyle.Fill; button.Margin = new Padding(0, 3, 0, 3);
        }
        private static Button MakeButton(string text, Action action)
        { Button b = new Button { Text = text }; StyleButton(b, false); b.Click += delegate { action(); }; return b; }
        private static void AddRow(TableLayoutPanel table, string label, Control control, int height)
        {
            int row = table.RowCount++; table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            table.Controls.Add(new Label { Text = label, ForeColor = Ink, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, row);
            control.Margin = new Padding(3, 4, 3, 4); table.Controls.Add(control, 1, row);
        }
        private static void AddWide(TableLayoutPanel table, Control control, int height)
        {
            int row = table.RowCount++; table.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            control.Dock = DockStyle.Fill; table.Controls.Add(control, 0, row); table.SetColumnSpan(control, 2);
        }
    }
}
