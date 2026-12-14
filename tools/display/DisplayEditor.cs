using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml.Linq;

internal sealed class DisplayEditor : Form
{
    private static readonly Color Background = Color.FromArgb(19, 24, 30);
    private static readonly Color PanelColor = Color.FromArgb(27, 34, 42);
    private static readonly Color Line = Color.FromArgb(49, 61, 71);
    private static readonly Color Ink = Color.FromArgb(228, 236, 242);
    private static readonly Color Muted = Color.FromArgb(159, 177, 191);
    private static readonly Color Accent = Color.FromArgb(101, 222, 195);
    private readonly InstrumentCanvas preview = new InstrumentCanvas { Dock = DockStyle.Fill };
    private readonly ListBox pages = new ListBox();
    private readonly Label file = new Label(), status = new Label(), heading = new Label(), hint = new Label();
    private readonly ComboBox components = new ComboBox(), donors = new ComboBox();
    private readonly Button save, add, remove, apply, swatch, selectAssets;
    private readonly NumericUpDown low = Number(), high = Number(), sample = Number();
    private readonly FlowLayoutPanel inspector;
    private DisplayPackage package;
    private DisplayArtwork art;
    private DisplayPackage.Page page;
    private XElement selection;
    private string filePath;
    private string assetRoot;
    private Color barColor;
    private bool synchronizing, dirty;

    private sealed class Choice
    {
        internal readonly DisplayPackage.Page Page;
        internal readonly XElement Element;
        internal Choice(DisplayPackage.Page page, XElement element) { Page = page; Element = element; }
        public override string ToString() { return Title(Element); }
    }

    internal DisplayEditor(string source = null)
    {
        Text = "AiM 仪表编辑器";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1360, 820);
        MinimumSize = new Size(1040, 690);
        Font = new Font("Microsoft YaHei UI", 9f);
        BackColor = Background;
        ForeColor = Ink;
        assetRoot = FindAssetRoot();

        var root = Grid(1, 3);
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        Controls.Add(root);
        var header = Grid(5, 1);
        header.BackColor = PanelColor;
        header.Padding = new Padding(18, 12, 12, 10);
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 199));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 126));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 123));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        header.Controls.Add(Label("AiM 仪表编辑器", 15, Ink), 0, 0);
        StyleLabel(file, "请选择 RaceStudio 导出配置", 9, Muted);
        file.AutoEllipsis = true;
        header.Controls.Add(file, 1, 0);
        header.Controls.Add(Button("打开配置", Open), 2, 0);
        header.Controls.Add(save = Button("另存配置", Save, true), 3, 0);
        header.Controls.Add(selectAssets = Button("图片目录", SelectAssetDirectory), 4, 0);
        root.Controls.Add(header, 0, 0);

        var columns = Grid(3, 1);
        columns.Padding = new Padding(12, 13, 12, 0);
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 272));
        root.Controls.Add(columns, 0, 1);

        var sidebar = Grid(1, 3);
        sidebar.BackColor = PanelColor;
        sidebar.Padding = new Padding(8, 4, 8, 9);
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        sidebar.Controls.Add(Label("仪表页面", 11, Ink), 0, 0);
        pages.Dock = DockStyle.Fill;
        pages.BackColor = PanelColor;
        pages.ForeColor = Ink;
        pages.BorderStyle = BorderStyle.None;
        pages.DrawMode = DrawMode.OwnerDrawFixed;
        pages.ItemHeight = 89;
        pages.DrawItem += DrawPage;
        pages.SelectedIndexChanged += (o, e) => ShowPage(pages.SelectedItem as DisplayPackage.Page);
        sidebar.Controls.Add(pages, 0, 1);
        sidebar.Controls.Add(remove = Button("从副本移除此页", TogglePage), 0, 2);
        columns.Controls.Add(sidebar, 0, 0);

        var center = Grid(1, 2);
        center.Margin = new Padding(10, 3, 10, 3);
        center.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        center.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        center.BackColor = PanelColor;
        var previewBar = Grid(3, 1);
        previewBar.Padding = new Padding(9, 1, 8, 1);
        previewBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        previewBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
        previewBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108));
        previewBar.Controls.Add(Label("表盘预览 · 示例读数", 10, Muted), 0, 0);
        var icons = new CheckBox { Text = "点亮状态灯", ForeColor = Ink, Dock = DockStyle.Fill };
        icons.CheckedChanged += (o, e) => { preview.ActiveIcons = icons.Checked; preview.Invalidate(); };
        previewBar.Controls.Add(icons, 1, 0);
        previewBar.Controls.Add(Button("AiM 图库", ShowGallery), 2, 0);
        center.Controls.Add(previewBar, 0, 0);
        center.Controls.Add(preview, 0, 1);
        preview.Selected += SelectItem;
        preview.Moved += MoveItem;
        columns.Controls.Add(center, 1, 0);

        inspector = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = PanelColor, Padding = new Padding(12),
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        StyleLabel(heading, "控件设置", 12, Ink);
        heading.Dock = DockStyle.None;
        AddInspector(heading, 31);
        ConfigureCombo(components);
        components.SelectedIndexChanged += (o, e) => { if (!synchronizing && components.SelectedItem is Choice) SelectItem(((Choice)components.SelectedItem).Element); };
        AddInspector(components, 29);
        StyleLabel(hint, "在表盘上点击选择，拖动调整位置。", 9, Muted);
        hint.Dock = DockStyle.None;
        AddInspector(hint, 54);
        AddInspector(Label("下限", 9, Muted), 21);
        AddInspector(low, 30);
        AddInspector(Label("上限", 9, Muted), 21);
        AddInspector(high, 30);
        AddInspector(Label("示例读数", 9, Muted), 21);
        AddInspector(sample, 30);
        sample.ValueChanged += (o, e) => { if (!synchronizing) { preview.Sample = sample.Value; preview.Invalidate(); } };
        AddInspector(swatch = Button("横条颜色", PickColor), 35);
        ConfigureCombo(donors);
        AddInspector(donors, 28);
        AddInspector(apply = Button("应用横条设置", ApplyBar, true), 39);
        AddInspector(add = Button("添加读数或图标", AddItem), 39);
        columns.Controls.Add(inspector, 2, 0);

        StyleLabel(status, "打开 .zconf2 后可编辑页面和控件。", 9, Muted);
        status.Padding = new Padding(14, 0, 10, 0);
        root.Controls.Add(status, 0, 2);
        FormClosing += (o, e) => { if (!ConfirmDiscard()) e.Cancel = true; };
        FormClosed += (o, e) => { if (art != null) art.Dispose(); };
        RefreshInspector();
        if (source != null) Shown += (o, e) => Run(() => LoadFile(source));
    }

    private static TableLayoutPanel Grid(int cols, int rows)
    {
        return new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = cols, RowCount = rows, Margin = Padding.Empty };
    }

    private static Label Label(string text, int size, Color color)
    {
        var label = new Label();
        StyleLabel(label, text, size, color);
        return label;
    }

    private static void StyleLabel(Label label, string text, int size, Color color)
    {
        label.Text = text;
        label.Dock = DockStyle.Fill;
        label.TextAlign = ContentAlignment.MiddleLeft;
        label.ForeColor = color;
        label.Font = new Font("Microsoft YaHei UI", size, size > 10 ? FontStyle.Bold : FontStyle.Regular);
    }

    private static Button Button(string text, Action action, bool primary = false)
    {
        var button = new Button { Text = text, Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Color.FromArgb(36, 47, 58), ForeColor = primary ? Background : Ink,
            Margin = new Padding(3), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderColor = primary ? Accent : Line;
        button.Click += (o, e) => action();
        return button;
    }

    private static NumericUpDown Number()
    {
        return new NumericUpDown { DecimalPlaces = 2, Increment = .1m, Minimum = -1000000,
            Maximum = 1000000, BackColor = Background, ForeColor = Ink, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Right };
    }

    private static void ConfigureCombo(ComboBox combo)
    {
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.BackColor = Background;
        combo.ForeColor = Ink;
        combo.FlatStyle = FlatStyle.Flat;
    }

    private void AddInspector(Control control, int height)
    {
        control.Dock = DockStyle.None;
        control.Margin = new Padding(1, 0, 1, 4);
        control.Size = new Size(223, height);
        inspector.Controls.Add(control);
    }

    private static string FindAssetRoot()
    {
        var roots = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed).SelectMany(d => new[] {
            Path.Combine(d.RootDirectory.FullName, "AIM_SPORT", "RaceStudio3"),
            Path.Combine(d.RootDirectory.FullName, "Program Files", "AiM", "RaceStudio3") });
        return roots.FirstOrDefault(path => Directory.Exists(Path.Combine(path, "aim", "resources", "overlay"))) ?? AppDomain.CurrentDomain.BaseDirectory;
    }

    private void SelectAssetDirectory()
    {
        using (var dialog = new FolderBrowserDialog { Description = "选择 RaceStudio3 安装目录", SelectedPath = assetRoot })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            if (!Directory.Exists(Path.Combine(dialog.SelectedPath, "aim", "resources", "overlay")))
            { status.Text = "所选目录没有 AiM 表盘图片，请选择 RaceStudio3 安装目录。"; return; }
            assetRoot = dialog.SelectedPath;
            if (package != null) LoadArtwork();
        }
    }

    private void Open()
    {
        if (!ConfirmDiscard()) return;
        using (var dialog = new OpenFileDialog { Filter = "RaceStudio 配置 (*.zconf2)|*.zconf2" })
            if (dialog.ShowDialog(this) == DialogResult.OK) Run(() => LoadFile(dialog.FileName));
    }

    private void LoadFile(string path)
    {
        var loaded = new DisplayPackage(path);
        package = loaded;
        filePath = path;
        file.Text = Path.GetFileName(path);
        dirty = false;
        LoadArtwork();
        pages.Items.Clear();
        pages.Items.AddRange(package.Pages.Cast<object>().ToArray());
        pages.SelectedIndex = pages.Items.Count - 1;
        status.Text = "已打开 · " + package.Pages.Count + " 页";
    }

    private void LoadArtwork()
    {
        var previous = art;
        art = new DisplayArtwork(package, assetRoot);
        preview.Art = art;
        pages.Invalidate();
        preview.Invalidate();
        if (previous != null) previous.Dispose();
    }

    private bool ConfirmDiscard()
    {
        return !dirty || MessageBox.Show(this, "这份副本还有未保存的改动。放弃改动？", Text,
            MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    private void Save()
    {
        if (package == null) return;
        using (var dialog = new SaveFileDialog { Filter = "RaceStudio 配置 (*.zconf2)|*.zconf2", AddExtension = true,
            OverwritePrompt = false, FileName = Path.GetFileNameWithoutExtension(filePath) + "-Edited.zconf2" })
            if (dialog.ShowDialog(this) == DialogResult.OK) Run(() =>
            {
                package.Save(dialog.FileName);
                dirty = false;
                status.Text = "已校验并另存 · " + Path.GetFileName(dialog.FileName);
            });
    }

    private void DrawPage(object sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 || art == null) return;
        var item = (DisplayPackage.Page)pages.Items[args.Index];
        Rectangle box = args.Bounds;
        bool current = (args.State & DrawItemState.Selected) != 0;
        using (var brush = new SolidBrush(current ? Color.FromArgb(46, 70, 71) : PanelColor)) args.Graphics.FillRectangle(brush, box);
        if (current) using (var brush = new SolidBrush(Accent)) args.Graphics.FillRectangle(brush, box.X, box.Y, 3, box.Height);
        Bitmap icon = art.Thumbnail(item);
        if (icon != null) args.Graphics.DrawImage(icon, new Rectangle(box.X + 8, box.Y + 7, 103, 61));
        string title = item.Name + (item.Removed ? "　已移除" : "");
        TextRenderer.DrawText(args.Graphics, title, Font, new Rectangle(box.X + 9, box.Y + 67, box.Width - 11, 19), item.Removed ? Muted : Ink);
    }

    private static IEnumerable<Choice> Choices(DisplayPackage.Page model)
    {
        foreach (var mask in model.Masks)
        {
            if (DisplayPackage.Children(mask, "Digit").Any() || DisplayPackage.Bar(mask) != null)
                yield return new Choice(model, mask);
            foreach (var icon in DisplayPackage.Children(mask, "AiM_Icona")) yield return new Choice(model, icon);
        }
    }

    private void ShowPage(DisplayPackage.Page current)
    {
        page = current;
        preview.Page = page;
        itemsSync(() =>
        {
            components.Items.Clear();
            if (page != null) components.Items.AddRange(Choices(page).Cast<object>().ToArray());
        });
        var choices = components.Items.OfType<Choice>();
        var preferred = choices.FirstOrDefault(c => c.ToString() == "TURBO P") ?? choices.FirstOrDefault();
        SelectItem(preferred == null ? null : preferred.Element);
    }

    private void itemsSync(Action action)
    {
        synchronizing = true;
        try { action(); } finally { synchronizing = false; }
    }

    private static string Title(XElement element)
    {
        if (DisplayPackage.Kind(element, "AiM_Icona"))
        {
            string icon = DisplayPackage.Get(element, "OVERLAY2_ICONA_FEATUREKEY");
            return icon.Length > 0 ? icon.Replace('_', ' ') : "状态图标";
        }
        string name = DisplayPackage.Get(DisplayPackage.Axis(element), "lnm");
        return name.Length > 0 ? name : "仪表控件";
    }

    private void SelectItem(XElement item)
    {
        selection = item;
        preview.Selection = item;
        preview.Sample = null;
        itemsSync(() => components.SelectedItem = components.Items.OfType<Choice>().FirstOrDefault(c => c.Element == item));
        RefreshInspector();
        preview.Invalidate();
    }

    private void RefreshInspector()
    {
        bool included = page != null && !page.Removed;
        bool gauge = included && selection != null && DisplayPackage.Kind(selection, "GMaskParam");
        bool editable = gauge && DisplayPackage.IsEditableBar(selection);
        var templates = gauge && !editable ? page.Masks.Where(n => DisplayPackage.CanAddBar(selection, n)).ToArray() : new XElement[0];
        save.Enabled = package != null;
        selectAssets.Enabled = true;
        remove.Enabled = page != null && (page.Removed || package.Pages.Count(p => !p.Removed) > 1);
        remove.Text = page != null && page.Removed ? "恢复此页" : "从副本移除此页";
        add.Enabled = included;
        low.Enabled = high.Enabled = sample.Enabled = apply.Enabled = editable || templates.Length > 0;
        swatch.Enabled = editable;
        heading.Text = selection == null ? "控件设置" : Title(selection);
        hint.Text = page != null && page.Removed ? "此页会从导出的副本中移除。" : selection == null ?
            "在表盘上点击选择，拖动调整位置。" : "拖动调整位置" + (gauge ? " · " + DisplayPackage.Get(DisplayPackage.Axis(selection), "UDM") : "");
        donors.Visible = templates.Length > 0;
        itemsSync(() =>
        {
            donors.Items.Clear();
            donors.Items.AddRange(templates.Select(n => new Choice(page, n)).Cast<object>().ToArray());
            if (donors.Items.Count > 0) donors.SelectedIndex = 0;
            low.Value = editable ? DisplayPackage.Boundary(selection, 0) : -1m;
            high.Value = editable ? DisplayPackage.Boundary(selection, 1) : 2m;
            sample.Value = Math.Max(low.Minimum, (low.Value + high.Value) / 2);
        });
        barColor = editable ? InstrumentCanvas.ColorValue(DisplayPackage.Get(DisplayPackage.Bar(selection), "COL"), Color.Gold) : Color.Gold;
        swatch.BackColor = Color.FromArgb(barColor.R, barColor.G, barColor.B);
        swatch.ForeColor = SwatchText(swatch.BackColor);
        if (editable || templates.Length > 0) preview.Sample = sample.Value;
        apply.Text = templates.Length > 0 ? "加横条并应用" : "应用横条设置";
    }

    private void PickColor()
    {
        using (var dialog = new ColorDialog { Color = barColor, FullOpen = true })
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                barColor = dialog.Color;
                swatch.BackColor = barColor;
                swatch.ForeColor = SwatchText(barColor);
            }
    }

    private static Color SwatchText(Color color)
    {
        return .2126 * color.R + .7152 * color.G + .0722 * color.B > 145 ? Color.Black : Color.White;
    }

    private void ApplyBar()
    {
        Run(() =>
        {
            if (low.Value >= high.Value) throw new InvalidDataException("上限必须大于下限。");
            decimal value = sample.Value;
            if (DisplayPackage.IsEditableBar(selection))
                package.SetBar(page, selection, low.Value, high.Value, "0x" + barColor.ToArgb().ToString("x8"));
            else
            {
                string id = DisplayPackage.MaskId(selection);
                package.AddBar(page, selection, ((Choice)donors.SelectedItem).Element, low.Value, high.Value);
                ShowPage(page);
                SelectItem(page.Masks.Single(m => DisplayPackage.MaskId(m) == id));
            }
            sample.Value = value;
            preview.Sample = value;
            Changed("已应用横条设置");
        });
    }

    private void MoveItem(XElement item, int x, int y)
    {
        if (page == null || page.Removed) return;
        Run(() =>
        {
            var box = InstrumentCanvas.BoundsOf(item);
            if (box.X == x && box.Y == y) return;
            if (DisplayPackage.Kind(item, "AiM_Icona")) package.MoveIcon(page, item, x, y);
            else
            {
                CheckCollision(box, x, y, item);
                package.MoveGauge(page, item, x, y);
            }
            Changed("已移动 " + Title(item) + "  ·  X " + x + "  Y " + y);
        });
    }

    private void TogglePage()
    {
        if (page == null) return;
        page.Removed = !page.Removed;
        RefreshInspector();
        Changed(page.Removed ? "已标记移除此页，可点恢复" : "已恢复此页");
    }

    private void AddItem()
    {
        var options = package.Pages.SelectMany(Choices).GroupBy(c => c.ToString() + "/" + (DisplayPackage.Kind(c.Element, "AiM_Icona") ?
            "icon" : DisplayPackage.Bar(c.Element) != null ? "bar" : "digit")).Select(g => g.First())
            .OrderBy(c => c.ToString(), StringComparer.CurrentCultureIgnoreCase).ToArray();
        using (var dialog = new Form { Text = "添加读数或图标", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(540, 510), Font = Font, BackColor = PanelColor, ForeColor = Ink, MinimizeBox = false, MaximizeBox = false })
        {
            var list = new ListBox { Dock = DockStyle.Fill, BackColor = Background, ForeColor = Ink, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 46 };
            list.Items.AddRange(options.Cast<object>().ToArray());
            list.DrawItem += (o, e) => DrawChoice(list, e);
            var accept = Button("添加到当前页", () => { if (list.SelectedIndex >= 0) dialog.DialogResult = DialogResult.OK; }, true);
            var panel = Grid(1, 3);
            panel.Padding = new Padding(12);
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            panel.Controls.Add(Label("从已配置的读数和原厂图标中选一项", 9, Muted), 0, 0);
            panel.Controls.Add(list, 0, 1);
            panel.Controls.Add(accept, 0, 2);
            list.DoubleClick += (o, e) => accept.PerformClick();
            dialog.AcceptButton = accept;
            dialog.Controls.Add(panel);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            var choice = (Choice)list.SelectedItem;
            Run(() =>
            {
                var bounds = InstrumentCanvas.BoundsOf(choice.Element);
                var point = FindSpace(bounds);
                var item = package.Duplicate(choice.Page, choice.Element, page, point.X, point.Y);
                ShowPage(page);
                SelectItem(DisplayPackage.Kind(choice.Element, "AiM_Icona") ? DisplayPackage.Children(item, "AiM_Icona").Single() : item);
                Changed("已添加 " + choice + " · 可以拖动调整位置");
            });
        }
    }

    private void DrawChoice(ListBox list, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var choice = (Choice)list.Items[e.Index];
        var item = choice.Element;
        var rect = e.Bounds;
        using (var brush = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Color.FromArgb(46, 70, 71) : Background)) e.Graphics.FillRectangle(brush, rect);
        bool icon = DisplayPackage.Kind(item, "AiM_Icona");
        if (icon)
        {
            Bitmap bitmap = null;
            try { bitmap = art.Icon(DisplayPackage.IconFile(choice.Page, item, true)); }
            catch (InvalidOperationException) { }
            if (bitmap != null) e.Graphics.DrawImage(bitmap, new Rectangle(rect.X + 7, rect.Y + 7, 31, 31));
        }
        else
        {
            e.Graphics.FillRectangle(Brushes.DimGray, rect.X + 7, rect.Y + 12, 30, 22);
            if (DisplayPackage.Bar(item) != null) e.Graphics.FillRectangle(Brushes.Gold, rect.X + 10, rect.Y + 28, 24, 3);
        }
        string kind = icon ? "图标" : DisplayPackage.Bar(item) != null ? "读数和横条" : "读数";
        TextRenderer.DrawText(e.Graphics, choice + "   ·   " + kind + "   ·   " + choice.Page.Name,
            Font, new Rectangle(rect.X + 49, rect.Y, rect.Width - 50, rect.Height), Ink, TextFormatFlags.VerticalCenter);
    }

    private Point FindSpace(RectangleF box)
    {
        int maxX = DisplayPackage.Int(page.Node, "WIDTH") - (int)box.Width;
        int maxY = DisplayPackage.Int(page.Node, "HEIGHT") - (int)box.Height;
        if (maxX < 0 || maxY < 0) throw new InvalidDataException("这个控件大于当前页面。");
        var used = page.Masks.Select(InstrumentCanvas.BoundsOf).ToArray();
        for (int y = 0; y <= maxY; y += 10)
            for (int x = 0; x <= maxX; x += 10)
                if (!used.Any(other => other.IntersectsWith(new RectangleF(x, y, box.Width, box.Height)))) return new Point(x, y);
        for (int y = 0; y <= maxY; y += 5)
            for (int x = 0; x <= maxX; x += 5)
                if (!used.Contains(new RectangleF(x, y, box.Width, box.Height))) return new Point(x, y);
        throw new InvalidDataException("当前页面没有可放置的位置。");
    }

    private void CheckCollision(RectangleF box, int x, int y, XElement moving)
    {
        if (page.Masks.Where(n => n != moving).Select(InstrumentCanvas.BoundsOf).Contains(new RectangleF(x, y, box.Width, box.Height)))
            throw new InvalidDataException("这里已经有一个同样尺寸的控件，请错开一点。");
    }

    private void ShowGallery()
    {
        if (art == null) { status.Text = "打开配置后可查看其中的 AiM 图标。"; return; }
        using (var dialog = new Form { Text = "AiM 图库", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(710, 495), BackColor = PanelColor, ForeColor = Ink, Font = Font })
        {
            var tiles = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(13) };
            foreach (var name in art.IconFiles.OrderBy(s => s))
            {
                Bitmap bitmap = art.Icon(name);
                if (bitmap == null) continue;
                var tile = new PictureBox { Image = bitmap, Size = new Size(60, 60), SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Background, Margin = new Padding(4), AccessibleName = Path.GetFileNameWithoutExtension(name) };
                tiles.Controls.Add(tile);
            }
            dialog.Controls.Add(tiles);
            dialog.ShowDialog(this);
        }
    }

    private void Changed(string summary)
    {
        dirty = true;
        status.Text = summary + " · 待另存";
        preview.Invalidate();
        pages.Invalidate();
    }

    private void Run(Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            string message = error is InvalidOperationException ? "此控件或布局格式暂不支持这项操作。" : error.Message;
            status.Text = message;
            MessageBox.Show(this, message, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new DisplayEditor(args.Length == 0 ? null : args[0]));
    }
}
