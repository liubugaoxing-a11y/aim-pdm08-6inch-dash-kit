using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

internal sealed class DisplayArtwork : IDisposable
{
    private readonly DisplayPackage package;
    private readonly string assetRoot;
    private readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>(StringComparer.OrdinalIgnoreCase);

    internal DisplayArtwork(DisplayPackage package, string root)
    {
        this.package = package;
        assetRoot = root;
    }

    internal Bitmap PageImage(DisplayPackage.Page page)
    {
        string relative = DisplayPackage.Get(page.Node, "PATH_IMAGE").Replace('/', Path.DirectorySeparatorChar);
        string prefix = Path.Combine(assetRoot, "aim", "resources", "overlay") + Path.DirectorySeparatorChar;
        if (!relative.StartsWith(Path.Combine("aim", "resources", "overlay") + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase)) return null;
        string path = Path.GetFullPath(Path.Combine(assetRoot, relative));
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return null;
        Bitmap image;
        if (!cache.TryGetValue(path, out image))
        {
            if (File.Exists(path))
                using (var original = Image.FromFile(path)) image = new Bitmap(original);
            cache[path] = image;
        }
        return image;
    }

    internal Bitmap Thumbnail(DisplayPackage.Page page) { return Lookup(page.Id + ".png"); }

    internal Bitmap Icon(string path)
    {
        return path.Length == 0 ? null : Lookup("allic/" + path.Split('/').Last());
    }

    internal IEnumerable<string> IconFiles { get { return package.Artwork.Keys.Where(k => k.StartsWith("allic/")); } }

    private Bitmap Lookup(string key)
    {
        Bitmap bitmap;
        if (cache.TryGetValue(key, out bitmap)) return bitmap;
        byte[] data;
        if (!package.Artwork.TryGetValue(key, out data)) return null;
        if (key.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) bitmap = ReadTga(data);
        else using (var stream = new MemoryStream(data))
             using (var original = Image.FromStream(stream)) bitmap = new Bitmap(original);
        cache.Add(key, bitmap);
        return bitmap;
    }

    private static Bitmap ReadTga(byte[] bytes)
    {
        if (bytes.Length < 18 || bytes[1] != 0) return null;
        bool grayscale = bytes[2] == 3 || bytes[2] == 11;
        if (!grayscale && bytes[2] != 2 && bytes[2] != 10) return null;
        int w = bytes[12] | (bytes[13] << 8), h = bytes[14] | (bytes[15] << 8), depth = bytes[16];
        int pixelBytes = depth / 8;
        if (w < 1 || h < 1 || w > 1024 || h > 1024 || (grayscale ? depth != 8 : depth != 16 && depth != 24 && depth != 32)) return null;
        int position = 18 + bytes[0], pixel = 0;
        bool top = (bytes[17] & 32) != 0, right = (bytes[17] & 16) != 0, alpha = (bytes[17] & 15) != 0;
        var result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        while (position < bytes.Length && pixel < w * h)
        {
            bool packed = bytes[2] == 10 || bytes[2] == 11;
            int header = packed ? bytes[position++] : 0;
            int count = (header & 127) + 1;
            bool repeat = (header & 128) != 0;
            if (position + pixelBytes * (repeat ? 1 : count) > bytes.Length || pixel + count > w * h) break;
            Color color = Color.Transparent;
            for (int i = 0; i < count; i++)
            {
                if (!repeat || i == 0)
                {
                    if (grayscale) color = Color.FromArgb(bytes[position], bytes[position], bytes[position]);
                    else if (depth == 16)
                    {
                        int value = bytes[position] | (bytes[position + 1] << 8);
                        color = Color.FromArgb(!alpha || (value & 32768) != 0 ? 255 : 0,
                            ((value >> 10) & 31) * 255 / 31, ((value >> 5) & 31) * 255 / 31, (value & 31) * 255 / 31);
                    }
                    else color = Color.FromArgb(depth == 32 && alpha ? bytes[position + 3] : 255,
                        bytes[position + 2], bytes[position + 1], bytes[position]);
                    position += pixelBytes;
                }
                int x = pixel % w, y = pixel / w;
                result.SetPixel(right ? w - 1 - x : x, top ? y : h - 1 - y, color);
                pixel++;
            }
        }
        if (pixel == w * h) return result;
        result.Dispose();
        return null;
    }

    public void Dispose() { foreach (var image in cache.Values.Where(i => i != null)) image.Dispose(); }
}

internal sealed class InstrumentCanvas : Control
{
    internal DisplayPackage.Page Page;
    internal DisplayArtwork Art;
    internal XElement Selection;
    internal decimal? Sample;
    internal bool ActiveIcons;
    internal event Action<XElement> Selected;
    internal event Action<XElement, int, int> Moved;
    private Point start;
    private PointF drag;
    private XElement dragged;

    internal InstrumentCanvas()
    {
        BackColor = Color.FromArgb(13, 16, 20);
        DoubleBuffered = true;
    }

    private RectangleF Surface()
    {
        int w = DisplayPackage.Int(Page.Node, "WIDTH"), h = DisplayPackage.Int(Page.Node, "HEIGHT");
        float scale = Math.Max(.05f, Math.Min((Width - 34f) / w, (Height - 34f) / h));
        return new RectangleF((Width - scale * w) / 2, (Height - scale * h) / 2, scale * w, scale * h);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (Page == null) return;
        var bounds = Surface();
        float scale = bounds.Width / DisplayPackage.Int(Page.Node, "WIDTH");
        var p = new PointF((e.X - bounds.X) / scale, (e.Y - bounds.Y) / scale);
        var hit = Page.Masks.Reverse().SelectMany(m => DisplayPackage.Children(m, "AiM_Icona").Concat(new[] { m }))
            .Where(m => BoundsOf(m).Contains(p)).OrderBy(m => BoundsOf(m).Width * BoundsOf(m).Height).FirstOrDefault();
        if (hit == null || e.Button != MouseButtons.Left) return;
        if (Selected != null) Selected(hit);
        dragged = hit;
        start = e.Location;
        drag = PointF.Empty;
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragged == null) return;
        float scale = Surface().Width / DisplayPackage.Int(Page.Node, "WIDTH");
        if (Math.Abs(e.X - start.X) + Math.Abs(e.Y - start.Y) >= 4 || !drag.IsEmpty)
        {
            drag = new PointF((e.X - start.X) / scale, (e.Y - start.Y) / scale);
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        var item = dragged;
        var offset = drag;
        dragged = null;
        drag = PointF.Empty;
        Capture = false;
        if (item == null || offset.IsEmpty || Moved == null) return;
        RectangleF box = BoundsOf(item);
        int x = (int)Math.Max(0, Math.Min(DisplayPackage.Int(Page.Node, "WIDTH") - box.Width, Math.Round(box.X + offset.X)));
        int y = (int)Math.Max(0, Math.Min(DisplayPackage.Int(Page.Node, "HEIGHT") - box.Height, Math.Round(box.Y + offset.Y)));
        Moved(item, x, y);
        Invalidate();
    }

    internal static RectangleF BoundsOf(XElement mask)
    {
        int parentX = 0, parentY = 0;
        if (DisplayPackage.Kind(mask, "AiM_Icona"))
        {
            parentX = DisplayPackage.Int(mask.Parent, "XPOS");
            parentY = DisplayPackage.Int(mask.Parent, "YPOS");
        }
        return new RectangleF(parentX + DisplayPackage.Int(mask, "XPOS"), parentY + DisplayPackage.Int(mask, "YPOS"),
            DisplayPackage.Int(mask, "WIDTH"), DisplayPackage.Int(mask, "HEIGHT"));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (Page == null) return;
        RectangleF sheet = Surface();
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        int w = DisplayPackage.Int(Page.Node, "WIDTH"), h = DisplayPackage.Int(Page.Node, "HEIGHT");
        g.TranslateTransform(sheet.Left, sheet.Top);
        g.ScaleTransform(sheet.Width / w, sheet.Height / h);
        g.SetClip(new Rectangle(0, 0, w, h));
        var background = Art.PageImage(Page);
        g.FillRectangle(Brushes.Black, 0, 0, w, h);
        if (background != null) g.DrawImage(background, new Rectangle(0, 0, w, h));
        foreach (var mask in DisplayPackage.Blocks("Mask", Page.Compiled.Body))
        {
            bool selected = Selection != null && BoundsOf(Selection).X == N(mask.Body, "M_XPOS") &&
                BoundsOf(Selection).Y == N(mask.Body, "M_YPOS") && BoundsOf(Selection).Width == N(mask.Body, "M_WIDTH") &&
                BoundsOf(Selection).Height == N(mask.Body, "M_HEIGHT");
            foreach (var bar in DisplayPackage.Blocks("BrTr", mask.Body)) PaintBar(g, bar.Body, selected);
            foreach (var digit in DisplayPackage.Blocks("Digi", mask.Body)) PaintDigit(g, digit.Body, selected);
            foreach (var label in DisplayPackage.Blocks("Labe", mask.Body)) PaintText(g, label.Body, "", ReadText(label.Body, "TEXT"));
            foreach (var item in DisplayPackage.Blocks("Icon", mask.Body)) PaintIcon(g, item.Body);
        }
        if (Selection != null)
            using (var border = new Pen(Color.FromArgb(95, 214, 193), 2))
            {
                RectangleF frame = BoundsOf(Selection);
                if (!drag.IsEmpty) { frame.Offset(drag); border.DashStyle = DashStyle.Dash; }
                g.DrawRectangle(border, Rectangle.Round(frame));
            }
    }

    private static string F(string data, string name) { return DisplayPackage.Field(data, name); }
    private static string ReadText(string data, string name) { return DisplayPackage.Decode(F(data, name)); }
    private static float N(string data, string name)
    {
        float value;
        return Single.TryParse(F(data, name), System.Globalization.NumberStyles.Float, DisplayPackage.Invariant, out value) ? value : 0;
    }

    internal static Color ColorValue(string hex, Color fallback)
    {
        uint argb;
        return hex.StartsWith("0x") && UInt32.TryParse(hex.Substring(2), System.Globalization.NumberStyles.HexNumber,
            DisplayPackage.Invariant, out argb) ? Color.FromArgb(unchecked((int)argb)) : fallback;
    }

    private void PaintBar(Graphics g, string body, bool selected)
    {
        var box = new RectangleF(N(body, "XPOS"), N(body, "YPOS"), N(body, "WIDTH"), N(body, "HEIGHT"));
        if (box.Width <= 0 || box.Height <= 0) return;
        var points = new[] { new PointF(N(body, "XStart1"), N(body, "YStart1")),
            new PointF(N(body, "XEnd1"), N(body, "YEnd1")), new PointF(N(body, "XEnd2"), N(body, "YEnd2")),
            new PointF(N(body, "XStart2"), N(body, "YStart2")) };
        if (points.All(p => p == PointF.Empty)) return;
        float left = points.Min(p => p.X), right = points.Max(p => p.X);
        float top = points.Min(p => p.Y), bottom = points.Max(p => p.Y);
        var state = g.Save();
        using (var shape = new GraphicsPath())
        {
            shape.AddPolygon(points);
            g.SetClip(shape, CombineMode.Intersect);
            float min = N(body, "VAL_SCALA_0"), max = N(body, "VAL_SCALA_1");
            float fraction = selected && Sample.HasValue && min != max ? ((float)Sample.Value - min) / (max - min) : .76f;
            if (bottom > top && right > left)
            {
                g.FillRectangle(Brushes.DimGray, left, top, right - left, bottom - top);
                using (var fill = new SolidBrush(ColorValue(F(body, "COL"), Color.Gold)))
                    g.FillRectangle(fill, left, top, (right - left) * Math.Min(1, Math.Max(0, fraction)), bottom - top);
            }
        }
        g.Restore(state);
    }

    private void PaintDigit(Graphics g, string body, bool selected)
    {
        int decimals = Math.Min(4, Math.Max(0, (int)N(body, "NDEC_SCELTO")));
        string label = ReadText(body, "LB_TEXT"), value = "—";
        if (selected && Sample.HasValue) value = Sample.Value.ToString("F" + decimals, DisplayPackage.Invariant);
        else if (F(body, "FORMAT").IndexOf("gear", StringComparison.OrdinalIgnoreCase) >= 0 || F(body, "FID") == "1567") value = "N";
        else
        {
            decimal demonstration;
            if (ExampleValue(label, ReadText(body, "UDM_ID"), out demonstration))
                value = demonstration.ToString("F" + decimals, DisplayPackage.Invariant);
        }
        PaintText(g, body, "", value);
        PaintText(g, body, "LB_", label);
        PaintText(g, body, "UDM_", ReadText(body, "UDM_ID"));
    }

    private static bool ExampleValue(string name, string unit, out decimal value)
    {
        switch (name.ToUpperInvariant())
        {
            case "TURBO P": value = .78m; return true;
            case "OIL P": value = 2.2m; return true;
            case "BRAKEPRESS": value = 0m; return true;
            case "RPM": value = 5280m; return true;
            case "FUEL L": value = 24.1m; return true;
            case "OIL TEMP": value = 86m; return true;
            case "WATERTEMP": value = 88m; return true;
            case "AIRTEMP": value = 29m; return true;
            case "THROTTLE": value = 57m; return true;
        }
        if (String.Equals(unit, "km/h", StringComparison.OrdinalIgnoreCase)) { value = 86m; return true; }
        value = 0m;
        return false;
    }

    private static void PaintText(Graphics g, string body, string prefix, string value)
    {
        int height = (int)N(body, prefix + "HEIGHT"), width = (int)N(body, prefix + "WIDTH");
        if (height < 1 || width < 1 || value.Length == 0) return;
        float x = N(body, prefix + "XPOS"), y = N(body, prefix + "YPOS");
        string align = F(body, prefix + "POS_ALIGN");
        using (var font = new Font("Segoe UI", Math.Max(6, height * .85f), GraphicsUnit.Pixel))
        using (var brush = new SolidBrush(ColorValue(F(body, prefix + "COLORE"), Color.White)))
        using (var format = new StringFormat(StringFormatFlags.NoWrap))
        {
            format.Alignment = align.EndsWith("r", StringComparison.Ordinal) ? StringAlignment.Far :
                align.EndsWith("c", StringComparison.Ordinal) ? StringAlignment.Center : StringAlignment.Near;
            format.LineAlignment = StringAlignment.Center;
            g.DrawString(value, font, brush, new RectangleF(x, y - height, width, height), format);
        }
    }

    private void PaintIcon(Graphics g, string data)
    {
        var icon = Art.Icon(F(data, ActiveIcons ? "ICO_PATH_1" : "ICO_PATH_0")) ?? Art.Icon(F(data, "ICO_PATH_1"));
        if (icon != null) g.DrawImage(icon, new RectangleF(N(data, "XPOS"), N(data, "YPOS"), N(data, "WIDTH"), N(data, "HEIGHT")));
    }
}
