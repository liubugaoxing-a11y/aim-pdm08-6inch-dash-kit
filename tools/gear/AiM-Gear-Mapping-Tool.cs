using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

internal sealed class GearPage
{
    internal readonly string Name;
    internal readonly int Encoded, Other;

    internal GearPage(string name, int encoded, int other)
    {
        Name = name;
        Encoded = encoded;
        Other = other;
    }
}

internal sealed class GearProfile
{
    private const long EntryLimit = 16000000;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private static readonly Encoding Bytes = Encoding.GetEncoding(28591);
    private static readonly Regex LayoutPath = new Regex(@"/Overlay2_\d{8}_\d{6}/overlay\.ov3\.xml$", RegexOptions.IgnoreCase);
    private static readonly Regex ConfigPath = new Regex(@"^[^/]+/[^/]+\.aimcfg$", RegexOptions.IgnoreCase);
    private static readonly Regex MapRow = new Regex(@"(?m)^p(?<slot>\d+)=(?<code>-?\d+)\|\r\nc\k<slot>=(?<label>[^|\r\n]+)\|\r\n");

    internal readonly List<GearPage> Pages = new List<GearPage>();
    internal readonly string ConfigMember, MathMember, ChannelName;
    internal readonly Dictionary<int, string> Current = new Dictionary<int, string>();
    internal readonly string SaveBlock;
    private readonly string configText, mathText, mathChannelId;
    private readonly Dictionary<int, string> rowIds = new Dictionary<int, string>();

    private GearProfile(ZipArchive zip)
    {
        Require(zip.Entries.Count <= 3000 && zip.Entries.Select(e => e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() == zip.Entries.Count,
            "配置包成员重复或数量异常。");
        ZipArchiveEntry config = Only(zip.Entries.Where(e => ConfigPath.IsMatch(e.FullName)), "找不到唯一的 RaceStudio 配置。");
        ConfigMember = config.FullName;
        configText = Utf8.GetString(Read(config));
        XDocument xml = Parse(configText);
        XElement root = Only(xml.Descendants("e").Where(e => Is(e, "Cfg")), "找不到配置名称。");
        XDocument[] layouts = zip.Entries.Where(e => LayoutPath.IsMatch(e.FullName) &&
            e.FullName.IndexOf("/expansions/", StringComparison.OrdinalIgnoreCase) < 0)
            .Select(e => Parse(Utf8.GetString(Read(e)))).ToArray();
        XElement[] axes = layouts.SelectMany(layout => layout.Descendants("e").Where(e => Is(e, "Digit")))
            .Select(AxisFor).Where(axis => axis != null && LooksLikeGear(axis)).ToArray();
        XElement[] channels = root.Descendants("e").Where(e => Is(e, "Canale") && axes.Any(a => SameChannel(a,
            Field(e, "FID"), Field(e, "IDFis"), Field(e, "FwChTyp")))).ToArray();
        XElement gear = channels.Length == 1 ? channels[0] : null;
        ChannelName = gear == null ? "" : Field(gear, "LabelLongName");
        mathChannelId = gear == null ? "" : Field(gear, "IDFis");
        string function = gear == null ? "" : Field(gear, "FID");
        string type = gear == null ? "" : Field(gear, "FwChTyp");
        foreach (XDocument layout in layouts)
            Pages.AddRange(ReadPages(layout, function, mathChannelId, type));

        if (gear == null || Pages.Count == 0) { SaveBlock = "挡位格没有唯一的可编辑通道，无法另存。"; return; }
        if (!Pages.Any(p => p.Encoded > 0) || Pages.Any(p => p.Other > 0))
        {
            SaveBlock = "检测到没有启用原生字符编码的挡位格。此版本只能预览这些页面。";
            return;
        }

        XElement conversion = gear.Elements("e").Where(e => Is(e, "SENS"))
            .SelectMany(e => e.Elements("e")).SingleOrDefault(e => Is(e, "ConvFunc") && Id(e) == "code");
        if (conversion == null) { SaveBlock = "这份配置没有实车通过的原生挡位编码表。"; return; }
        foreach (XElement row in conversion.Descendants("e").Where(e => Is(e, "CodiceConv")))
        {
            int code;
            string label = Field(row, "CodConvValOut");
            Require(int.TryParse(Field(row, "CodConvValIn"), NumberStyles.Integer, CultureInfo.InvariantCulture, out code) &&
                !Current.ContainsKey(code) && Regex.IsMatch(label, @"\A[0-9A-Za-z-]\z"), "原生挡位编码表的格式不受支持。");
            Current.Add(code, label);
            rowIds.Add(code, Id(row));
        }
        Require(Labels(5).Keys.All(Current.ContainsKey), "原生挡位编码表缺项，无法安全生成此文件。");

        var match = zip.Entries.Where(e => e.FullName.EndsWith("/mchs.cff", StringComparison.OrdinalIgnoreCase) &&
            e.FullName.IndexOf("/expansions/", StringComparison.OrdinalIgnoreCase) < 0)
            .Select(e => new { Entry = e, Text = Bytes.GetString(Read(e)) })
            .Where(e => Regex.IsMatch(e.Text, @"(?m)^idf=" + Regex.Escape(mathChannelId) + @"\|\r$")).ToArray();
        Require(match.Length == 1, "找不到唯一的编译挡位通道。");
        MathMember = match[0].Entry.FullName;
        mathText = match[0].Text;
        CompiledMath(Current, Current); // Validate both representations before allowing a save.
    }

    internal static Dictionary<int, string> Labels(int forwardGears)
    {
        Require(forwardGears == 5 || forwardGears == 6, "请选择五挡或六挡。");
        var labels = new Dictionary<int, string> { {-1, "R"}, {0, "N"} };
        for (int i = 1; i <= forwardGears; i++) labels.Add(i, i.ToString(CultureInfo.InvariantCulture));
        return labels;
    }

    private static XElement AxisFor(XElement digit)
    {
        string reference = Field(digit, "AXIS_REF");
        return digit.Parent.Elements("e").FirstOrDefault(e => Is(e, "Axis") && Id(e) == reference);
    }

    private static bool SameChannel(XElement axis, string function, string id, string type)
    {
        return id.Length != 0 && function.Length != 0 && type.Length != 0 && Field(axis, "idf") == id &&
            Field(axis, "fid") == function && Field(axis, "typ") == type;
    }

    private static bool LooksLikeGear(XElement axis)
    {
        return String.Equals(Field(axis, "FORMAT"), "gear", StringComparison.OrdinalIgnoreCase) ||
            Regex.IsMatch(Field(axis, "lnm").Trim(), @"\A(?:DisplayGear|Gear|GearText|GearLabel|Engaged\s*Gear|挡位|档位)\z",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    internal static IEnumerable<GearPage> ReadPages(XDocument layout, string function, string id, string type)
    {
        foreach (XElement page in layout.Descendants("e").Where(e => Is(e, "GPageParam")))
        {
            int encoded = 0, other = 0;
            foreach (XElement digit in page.Descendants("e").Where(e => Is(e, "Digit")))
            {
                XElement axis = AxisFor(digit);
                if (axis == null) continue;
                bool sharedGear = SameChannel(axis, function, id, type);
                if (sharedGear && Field(axis, "isEncodedValue") == "1") encoded++;
                else if (sharedGear || LooksLikeGear(axis)) other++;
            }
            if (encoded + other > 0)
            {
                string name = Field(page, "PAGE_NAME").Trim();
                yield return new GearPage(name.Length == 0 ? "页面 " + Id(page) : name, encoded, other);
            }
        }
    }

    internal static GearProfile Open(string path)
    {
        Require(path.EndsWith(".zconf2", StringComparison.OrdinalIgnoreCase), "请选择 RaceStudio 的 .zconf2 导出文件。");
        Require(new FileInfo(path).Length <= 64000000, "配置文件过大。");
        using (ZipArchive zip = ZipFile.OpenRead(path)) return new GearProfile(zip);
    }

    internal static void Save(string input, string output, int forwardGears)
    {
        input = Path.GetFullPath(input);
        output = Path.GetFullPath(output);
        Require(output.EndsWith(".zconf2", StringComparison.OrdinalIgnoreCase), "请用 .zconf2 扩展名保存。");
        if (File.Exists(output)) throw new IOException("已有同名文件，请换一个新的文件名。");
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Read))
            {
                var profile = new GearProfile(zip);
                Require(profile.SaveBlock == null, profile.SaveBlock);
                var labels = Labels(forwardGears);
                Require(labels.Keys.All(profile.Current.ContainsKey), "所选挡数在现有原生字符表里缺项。");
                var expected = new Dictionary<int, string>(profile.Current);
                foreach (var row in labels) expected[row.Key] = row.Value;
                byte[] config = Utf8.GetBytes(profile.EditableConfig(labels));
                byte[] math = Bytes.GetBytes(profile.CompiledMath(profile.Current, expected));
                using (ZipArchive result = ZipFile.Open(temp, ZipArchiveMode.Create))
                {
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        ZipArchiveEntry copy = result.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                        copy.LastWriteTime = entry.LastWriteTime;
                        using (Stream written = copy.Open())
                        {
                            if (entry.FullName == profile.ConfigMember) written.Write(config, 0, config.Length);
                            else if (entry.FullName == profile.MathMember) written.Write(math, 0, math.Length);
                            else using (Stream original = entry.Open()) original.CopyTo(written);
                        }
                    }
                }
                using (ZipArchive check = ZipFile.OpenRead(temp))
                {
                    var saved = new GearProfile(check);
                    Require(saved.SaveBlock == null &&
                        saved.Pages.Select(p => p.Name + "|" + p.Encoded).SequenceEqual(profile.Pages.Select(p => p.Name + "|" + p.Encoded)) &&
                        saved.Current.Count == expected.Count && expected.All(row => saved.Current.ContainsKey(row.Key) && saved.Current[row.Key] == row.Value),
                        "保存后的页或挡位映射校验失败。");
                }
            }
            File.Move(temp, output);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private string EditableConfig(Dictionary<int, string> labels)
    {
        string result = configText;
        foreach (var row in labels.Where(row => Current[row.Key] != row.Value))
        {
            string id = rowIds[row.Key];
            Require(!String.IsNullOrEmpty(id), "挡位映射行缺少编号。");
            string pattern = @"(<e c=""CodiceConv"" i=""" + Regex.Escape(id) + @""">)(.*?)(</e>)";
            Match match = Only(Regex.Matches(result, pattern, RegexOptions.Singleline).Cast<Match>(), "找不到要保存的挡位映射行。");
            string body = ReplaceUnique(match.Groups[2].Value,
                "<p n=\"CodConvValOut\">" + Current[row.Key] + "</p>", "<p n=\"CodConvValOut\">" + row.Value + "</p>");
            result = result.Substring(0, match.Groups[2].Index) + body + result.Substring(match.Groups[2].Index + match.Groups[2].Length);
        }
        return result;
    }

    private string CompiledMath(Dictionary<int, string> previous, Dictionary<int, string> next)
    {
        Match container = Section("CHSF").Match(mathText);
        Require(container.Success && container.Index == 0, "数学通道编译块格式不受支持。");
        string body = CheckedBody(container);
        int edits = 0;
        string changed = Section("MAT ").Replace(body, record =>
        {
            string mat = CheckedBody(record);
            Match sensor = Section("SENS").Match(mat);
            string sensorBody = CheckedBody(sensor);
            if (!sensorBody.StartsWith("idf=" + mathChannelId + "|\r\n", StringComparison.Ordinal))
                return record.Value;
            edits++;
            Require(sensorBody.Contains("\r\ncvt=4|\r\n"), "编译通道没有使用原生字符编码。");
            var parsed = new Dictionary<int, string>();
            string desired = MapRow.Replace(sensorBody, row =>
            {
                int code = Int32.Parse(row.Groups["code"].Value, CultureInfo.InvariantCulture);
                string label = row.Groups["label"].Value;
                Require(!parsed.ContainsKey(code) && previous.ContainsKey(code) && previous[code] == label,
                    "编译表与 RaceStudio 编辑表的现有映射不一致。");
                parsed.Add(code, label);
                if (next[code] == label) return row.Value;
                int at = row.Groups["label"].Index - row.Index;
                return row.Value.Substring(0, at) + next[code] + row.Value.Substring(at + label.Length);
            });
            Require(parsed.Count == previous.Count, "编译挡位映射缺项。");
            return Wrap("MAT ", mat.Substring(0, sensor.Index) + Wrap("SENS", desired) + mat.Substring(sensor.Index + sensor.Length));
        });
        Require(edits == 1, "编译文件内找不到唯一的挡位表。");
        return Wrap("CHSF", changed) + mathText.Substring(container.Length);
    }

    private static Regex Section(string tag)
    {
        tag = Regex.Escape(tag);
        return new Regex(@"<h" + tag + @"(\d{10})a>\r\n(.*?)<" + tag + @"(\d{6})>\r\n", RegexOptions.Singleline);
    }

    private static string CheckedBody(Match match)
    {
        Require(match.Success, "编译文件块缺失。");
        string body = match.Groups[2].Value;
        Require(Int32.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) == body.Length + 2 &&
            Int32.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) == Checksum(body), "编译文件块校验失败。");
        return body;
    }

    private static int Checksum(string body)
    {
        int sum = 23; // CR + LF included by RaceStudio.
        foreach (char c in body) sum = (sum + c) & 0xffff;
        return sum;
    }

    private static string Wrap(string tag, string body)
    {
        return "<h" + tag + (body.Length + 2).ToString("D10", CultureInfo.InvariantCulture) + "a>\r\n" +
            body + "<" + tag + Checksum(body).ToString("D6", CultureInfo.InvariantCulture) + ">\r\n";
    }

    private static string ReplaceUnique(string full, string old, string value)
    {
        int index = full.IndexOf(old, StringComparison.Ordinal);
        Require(index >= 0 && full.IndexOf(old, index + old.Length, StringComparison.Ordinal) < 0, "配置字段缺失或重复。");
        return full.Substring(0, index) + value + full.Substring(index + old.Length);
    }

    private static XDocument Parse(string text)
    {
        using (var input = new StringReader(text.TrimStart('\uFEFF')))
        using (XmlReader reader = XmlReader.Create(input, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null, MaxCharactersInDocument = EntryLimit }))
            return XDocument.Load(reader);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        Require(entry.Length <= EntryLimit, "配置成员过大。");
        using (Stream stream = entry.Open())
        using (var memory = new MemoryStream())
        {
            stream.CopyTo(memory);
            return memory.ToArray();
        }
    }

    private static string Field(XElement e, string name)
    {
        XElement property = e.Elements("p").FirstOrDefault(p => (string)p.Attribute("n") == name);
        return property == null ? "" : property.Value;
    }

    private static bool Is(XElement e, string kind) { return (string)e.Attribute("c") == kind; }
    private static string Id(XElement e) { return (string)e.Attribute("i") ?? ""; }

    private static T Only<T>(IEnumerable<T> values, string message)
    {
        T[] found = values.Take(2).ToArray();
        Require(found.Length == 1, message);
        return found[0];
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }
}

internal sealed class MappingWindow : Form
{
    private readonly Button save = new Button { Text = "另存全部挡位页", AutoSize = true, Enabled = false };
    private readonly Label source = new Label();
    private readonly Label status = new Label();
    private readonly ListView pages = new ListView();
    private readonly ComboBox gearCount = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 95, Enabled = false };
    private string input;
    private GearProfile profile;

    internal MappingWindow()
    {
        Text = "AiM 挡位映射工具";
        Font = new Font("Microsoft YaHei UI", 10);
        Size = new Size(760, 540);
        MinimumSize = new Size(630, 440);
        StartPosition = FormStartPosition.CenterScreen;
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(18) };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 65));
        Controls.Add(root);

        var title = new Label { Text = "AiM 挡位映射", Font = new Font("Microsoft YaHei UI", 19, FontStyle.Bold), Dock = DockStyle.Fill };
        root.Controls.Add(title, 0, 0);
        source.Text = "打开 RaceStudio 导出的 .zconf2 配置";
        source.AutoEllipsis = true;
        source.Dock = DockStyle.Fill;
        root.Controls.Add(source, 0, 1);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill };
        var open = new Button { Text = "打开配置", AutoSize = true };
        actions.Controls.Add(open);
        actions.Controls.Add(gearCount);
        actions.Controls.Add(save);
        root.Controls.Add(actions, 0, 2);
        open.Click += delegate { OpenProfile(); };
        save.Click += delegate { ExportProfile(); };

        pages.View = View.Details;
        pages.Dock = DockStyle.Fill;
        pages.FullRowSelect = true;
        pages.Columns.Add("有挡位显示的页面", 225);
        pages.Columns.Add("挡位格数", 110);
        pages.Columns.Add("编码方式", 225);
        root.Controls.Add(pages, 0, 3);

        status.Dock = DockStyle.Fill;
        status.TextAlign = ContentAlignment.MiddleLeft;
        status.Text = "写入规则：−1 → R，0 → N，1 到 6 对应同号数字。";
        root.Controls.Add(status, 0, 4);
    }

    private void OpenProfile()
    {
        using (var dialog = new OpenFileDialog { Filter = "RaceStudio 配置 (*.zconf2)|*.zconf2" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            input = dialog.FileName;
        }
        pages.Items.Clear();
        gearCount.Items.Clear();
        gearCount.Enabled = false;
        source.Text = Path.GetFileName(input);
        save.Enabled = false;
        try
        {
            profile = GearProfile.Open(input);
            foreach (GearPage item in profile.Pages.OrderBy(item => PageNumber(item.Name)))
                pages.Items.Add(new ListViewItem(new[] { item.Name, (item.Encoded + item.Other).ToString(),
                    item.Other == 0 ? "原生挡位字符" : "需要兼容的原生编码" }));
            save.Enabled = profile.SaveBlock == null;
            if (save.Enabled)
            {
                gearCount.Items.Add("5 挡");
                if (profile.Current.ContainsKey(6)) gearCount.Items.Add("6 挡");
                gearCount.SelectedIndex = gearCount.Items.Count - 1;
                gearCount.Enabled = true;
            }
            status.Text = profile.SaveBlock ?? String.Format(
                "检测到 {0} 页，共用通道 {1}。当前 −1 → {2}，0 → {3}。\r\n另存时将写入 R、N 和所选范围的前进挡。",
                profile.Pages.Count, profile.ChannelName, profile.Current[-1], profile.Current[0]);
        }
        catch (Exception ex) { status.Text = ex.Message; }
    }

    private static int PageNumber(string name)
    {
        Match match = Regex.Match(name, @"\A页面\s*(\d+)\z");
        int result;
        return match.Success && Int32.TryParse(match.Groups[1].Value, out result) ? result : Int32.MaxValue;
    }

    private void ExportProfile()
    {
        using (var dialog = new SaveFileDialog { Filter = "RaceStudio 配置 (*.zconf2)|*.zconf2", DefaultExt = "zconf2",
            InitialDirectory = Path.GetDirectoryName(input), FileName = Path.GetFileNameWithoutExtension(input) + "-Gear-Mapped.zconf2" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                GearProfile.Save(input, dialog.FileName, gearCount.SelectedIndex == 1 ? 6 : 5);
                status.Text = "已另存并核对 " + profile.Pages.Count + " 页。文件名 " + Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex) { status.Text = ex.Message; }
        }
    }
}

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 4 && args[0] == "--map")
        {
            try
            {
                GearProfile.Save(args[1], args[2], Int32.Parse(args[3], CultureInfo.InvariantCulture));
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new MappingWindow());
        return 0;
    }
}
