using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Xml;
using System.Xml.Serialization;

namespace LocalCrosshair
{
    public class Settings
    {
        public int Version = 1;
        public string Shape = "Cross";
        public int Size = 48;
        public int Thickness = 3;
        public int Gap = 5;
        public int Opacity = 100;
        public int ColorArgb = Color.FromArgb(95, 240, 179).ToArgb();
        public bool Outline = true;
        public bool CenterDot = true;
        public bool Enabled = true;
        public int OffsetX = 0;
        public int OffsetY = 0;
        public string Monitor = "";
        public int Hotkey = 0;

        public void Normalize()
        {
            if (Version != 1) throw new InvalidDataException("Неизвестная версия настроек.");
            if (Shape != "Cross" && Shape != "Dot" && Shape != "Circle" && Shape != "Image") Shape = "Cross";
            Size = Clamp(Size, 8, 512); Thickness = Clamp(Thickness, 1, 20);
            Gap = Clamp(Gap, 0, 80); Opacity = Clamp(Opacity, 5, 100);
            OffsetX = Clamp(OffsetX, -8000, 8000); OffsetY = Clamp(OffsetY, -8000, 8000);
            Hotkey = Clamp(Hotkey, 0, 2);
            ColorArgb = Color.FromArgb(255, Color.FromArgb(ColorArgb)).ToArgb();
            if (Monitor == null || Monitor.Length > 128) Monitor = "";
        }
        public static int Clamp(int n, int lo, int hi) { return Math.Max(lo, Math.Min(hi, n)); }
    }

    public sealed class Store
    {
        public readonly string DirectoryPath;
        public string ConfigPath { get { return Path.Combine(DirectoryPath, "settings.xml"); } }
        public string ImagePath { get { return Path.Combine(DirectoryPath, "custom.png"); } }
        public Store(string directory) { DirectoryPath = directory; }
        public Settings Load(out string warning)
        {
            warning = null;
            if (!File.Exists(ConfigPath)) return new Settings();
            try
            {
                if (new FileInfo(ConfigPath).Length > 65536) throw new InvalidDataException("Слишком большой файл настроек.");
                XmlReaderSettings options = new XmlReaderSettings();
                options.DtdProcessing = DtdProcessing.Prohibit; options.XmlResolver = null;
                using (XmlReader reader = XmlReader.Create(ConfigPath, options))
                {
                    Settings value = (Settings)new XmlSerializer(typeof(Settings)).Deserialize(reader);
                    value.Normalize(); return value;
                }
            }
            catch (Exception ex)
            {
                warning = "Настройки повреждены; загружены стандартные. " + ex.Message;
                return new Settings();
            }
        }
        public void Save(Settings value)
        {
            value.Normalize(); Directory.CreateDirectory(DirectoryPath);
            string temp = ConfigPath + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    new XmlSerializer(typeof(Settings)).Serialize(stream, value); stream.Flush(true);
                }
                Commit(temp, ConfigPath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public Bitmap ImportPng(string path)
        {
            Bitmap bitmap = PngLoader.Load(path);
            string temp = ImagePath + ".tmp";
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                bitmap.Save(temp, ImageFormat.Png);
                Commit(temp, ImagePath); return bitmap;
            }
            catch { bitmap.Dispose(); throw; }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        private static void Commit(string temp, string destination)
        {
            if (File.Exists(destination)) File.Replace(temp, destination, null);
            else File.Move(temp, destination);
        }
    }

    public static class PngLoader
    {
        public const int MaxBytes = 8 * 1024 * 1024;
        private static uint BigEndian(byte[] b, int i)
        { return ((uint)b[i] << 24) | ((uint)b[i + 1] << 16) | ((uint)b[i + 2] << 8) | b[i + 3]; }
        public static Bitmap Load(string path)
        {
            // Open once, restrict sharing and bound bytes BEFORE decoding with GDI+.
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 33 || stream.Length > MaxBytes) throw new InvalidDataException("PNG должен быть не больше 8 МБ.");
                byte[] header = new byte[24];
                if (stream.Read(header, 0, header.Length) != header.Length) throw new InvalidDataException("Обрезанный PNG.");
                byte[] signature = { 137, 80, 78, 71, 13, 10, 26, 10 };
                for (int i = 0; i < signature.Length; i++) if (header[i] != signature[i]) throw new InvalidDataException("Это не PNG. SVG и другие форматы не поддерживаются.");
                if (BigEndian(header, 8) != 13 || header[12] != 73 || header[13] != 72 || header[14] != 68 || header[15] != 82)
                    throw new InvalidDataException("Некорректный заголовок PNG.");
                uint w = BigEndian(header, 16), h = BigEndian(header, 20);
                if (w == 0 || h == 0 || w > 2048 || h > 2048) throw new InvalidDataException("Размер PNG: от 1 до 2048 пикселей по каждой стороне.");
                stream.Position = 0;
                using (Image decoded = Image.FromStream(stream, false, true))
                {
                    if (decoded.RawFormat.Guid != ImageFormat.Png.Guid || decoded.Width != w || decoded.Height != h)
                        throw new InvalidDataException("Некорректный формат изображения.");
                    Bitmap copy = new Bitmap(decoded.Width, decoded.Height, PixelFormat.Format32bppPArgb);
                    try
                    {
                        using (Graphics g = Graphics.FromImage(copy))
                        { g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy; g.DrawImageUnscaled(decoded, 0, 0); }
                        return copy;
                    }
                    catch { copy.Dispose(); throw; }
                }
            }
        }
    }
}
