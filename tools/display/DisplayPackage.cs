using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

internal sealed class DisplayPackage
{
    internal static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Encoding Bytes = Encoding.GetEncoding(28591);
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string source, layoutPath, displayPath, profilePath, rawLayout, rawDisplay;
    private readonly byte[] sourceHash;
    private readonly XDocument layout;
    private readonly Block display;
    internal readonly List<Page> Pages;
    internal readonly Dictionary<string, byte[]> Artwork = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

    internal sealed class Page
    {
        internal XElement Node;
        internal Block Compiled;
        internal int OriginalOrder;
        internal string OriginalName;
        internal readonly Dictionary<string, string> ChangedMasks = new Dictionary<string, string>();
        internal readonly HashSet<string> NewMasks = new HashSet<string>();
        internal bool Removed;
        internal string Id { get { return (string)Node.Attribute("i"); } }
        internal string Name { get { return Get(Node, "PAGE_NAME"); } }
        internal IEnumerable<XElement> Masks { get { return Children(Node, "GMaskParam"); } }
    }

    internal sealed class Block
    {
        internal string Body;
        internal int Start, Length;
    }

    internal DisplayPackage(string path)
    {
        source = Path.GetFullPath(path);
        using (var input = File.OpenRead(source))
        using (var sha = SHA256.Create())
        {
            sourceHash = sha.ComputeHash(input);
            input.Position = 0;
            using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
            {
                layoutPath = zip.Entries.Single(e => Regex.IsMatch(e.FullName,
                    @"/Overlay2_\d{8}_\d{6}/overlay\.ov3\.xml$", RegexOptions.IgnoreCase)).FullName;
                displayPath = layoutPath.Substring(0, layoutPath.LastIndexOf('/') + 1) + "disp.cff";
                profilePath = zip.Entries.Single(e => e.FullName.EndsWith(".aimcfg", StringComparison.OrdinalIgnoreCase)).FullName;
                rawLayout = Utf8.GetString(Read(zip.GetEntry(layoutPath)));
                rawDisplay = Bytes.GetString(Read(zip.GetEntry(displayPath)));
                string prefix = layoutPath.Substring(0, layoutPath.LastIndexOf('/') + 1);
                foreach (var entry in zip.Entries.Where(e => e.FullName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                    (e.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                     e.Name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) && e.Length <= 4000000))
                    Artwork[entry.FullName.Substring(prefix.Length)] = Read(entry);
            }
        }
        layout = XDocument.Parse(rawLayout);
        display = Blocks("OVL1", rawDisplay).Single();
        var compiledPages = Blocks("Page", display.Body);
        var pages = layout.Descendants("e").Where(n => Kind(n, "GPageParam"))
            .OrderBy(n => Int(n, "ORDINE")).ToArray();
        Require(compiledPages.Count == pages.Length && pages.Length > 0, "页面和编译配置不一致。");
        Pages = pages.Select((node, i) => new Page { Node = node, Compiled = compiledPages[i],
            OriginalOrder = Int(node, "ORDINE"), OriginalName = Get(node, "PAGE_NAME") }).ToList();
        foreach (var page in Pages)
            Require(Decode(Field(page.Compiled.Body, "NAME")) == page.Name, "页面名称和编译配置不一致。");
    }

    internal static string Get(XElement element, string name)
    {
        return element == null ? "" : (string)element.Elements("p").SingleOrDefault(p => (string)p.Attribute("n") == name) ?? "";
    }

    internal static int Int(XElement element, string name)
    {
        return Int32.Parse(Get(element, name), Invariant);
    }

    internal static IEnumerable<XElement> Children(XElement element, string kind)
    {
        return element.Elements("e").Where(e => Kind(e, kind));
    }

    internal static bool Kind(XElement element, string kind)
    {
        return (string)element.Attribute("c") == kind;
    }

    private static void Set(XElement node, string name, object value)
    {
        node.Elements("p").Single(p => (string)p.Attribute("n") == name).Value = Convert.ToString(value, Invariant);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static string Encode(string value) { return Bytes.GetString(Utf8.GetBytes(value)); }
    internal static string Decode(string value) { return Utf8.GetString(Bytes.GetBytes(value)); }

    internal static string Field(string body, string name)
    {
        return Regex.Match(body, @"(?m)^" + Regex.Escape(name) + @"=([^\r\n]*)\|\r\n").Groups[1].Value;
    }

    private static string Put(string body, string name, object value)
    {
        var pattern = new Regex(@"(?m)^" + Regex.Escape(name) + @"=[^\r\n]*\|\r\n");
        Require(pattern.IsMatch(body), "编译配置缺少字段 " + name + "。");
        return pattern.Replace(body, m => name + "=" + Convert.ToString(value, Invariant) + "|\r\n");
    }

    private static int Checksum(string body)
    {
        return body.Aggregate(23, (sum, ch) => (sum + ch) & 65535);
    }

    internal static List<Block> Blocks(string kind, string data)
    {
        var blocks = new List<Block>();
        string pattern = "<h" + kind + @"(\d{10})a>\r\n(.*?)<" + kind + @"(\d{6})>\r\n";
        foreach (Match m in Regex.Matches(data, pattern, RegexOptions.Singleline))
        {
            string body = m.Groups[2].Value;
            Require(Int32.Parse(m.Groups[1].Value, Invariant) == body.Length + 2 &&
                Int32.Parse(m.Groups[3].Value, Invariant) == Checksum(body), "仪表区块校验失败 " + kind + "。");
            blocks.Add(new Block { Body = body, Start = m.Index, Length = m.Length });
        }
        return blocks;
    }

    private static string Pack(string kind, string body)
    {
        return String.Format(Invariant, "<h{0}{1:0000000000}a>\r\n{2}<{0}{3:000000}>\r\n", kind,
            body.Length + 2, body, Checksum(body));
    }

    private static string Swap(string data, int start, int length, string value)
    {
        return data.Substring(0, start) + value + data.Substring(start + length);
    }

    private static string Swap(string data, Block block, string value) { return Swap(data, block.Start, block.Length, value); }

    internal static string MaskId(XElement mask) { return (string)mask.Attribute("i"); }
    internal static XElement Bar(XElement mask) { return Children(mask, "BargraphTrapezio").SingleOrDefault(); }
    internal static XElement Axis(XElement mask) { return Children(mask, "Axis").FirstOrDefault(); }

    private static Block MatchMask(string body, XElement node)
    {
        return Blocks("Mask", body).Single(b => Field(b.Body, "M_XPOS") == Get(node, "XPOS") &&
            Field(b.Body, "M_YPOS") == Get(node, "YPOS") && Field(b.Body, "M_WIDTH") == Get(node, "WIDTH") &&
            Field(b.Body, "M_HEIGHT") == Get(node, "HEIGHT"));
    }

    internal static bool CanAddBar(XElement target, XElement donor)
    {
        return target != donor && Bar(target) == null && Bar(donor) != null &&
            Children(target, "Axis").Count() == 1 && Children(donor, "Axis").Count() == 1 &&
            Children(target, "Digit").Count() == 1 && Children(donor, "Digit").Count() == 1 &&
            Get(Axis(target), "FORMAT") == "generico" && Get(Axis(donor), "FORMAT") == "generico" &&
            target.Elements("e").All(n => Kind(n, "Axis") || Kind(n, "Digit") || Kind(n, "Label")) &&
            donor.Elements("e").All(n => Kind(n, "Axis") || Kind(n, "Digit") || Kind(n, "Label") || Kind(n, "BargraphTrapezio")) &&
            Get(target, "WIDTH") == Get(donor, "WIDTH") && Get(target, "HEIGHT") == Get(donor, "HEIGHT") &&
            IsEditableBar(donor);
    }

    private static XElement[] Ends(XElement mask)
    {
        return Children(Bar(mask), "ScaleFSV").SelectMany(n => Children(n, "StepScale"))
            .OrderBy(n => Int(n, "POS_VAL_SCALA")).ToArray();
    }

    internal static bool IsEditableBar(XElement mask)
    {
        if (Bar(mask) == null) return false;
        var ends = Ends(mask);
        return ends.Length == 2 && ends.All(end => Get(end, "MODO_USO") == "EDITABLE");
    }

    internal static decimal Boundary(XElement mask, int index)
    {
        return Decimal.Parse(Get(Ends(mask)[index], "VAL_SCALA"), Invariant);
    }

    internal void AddBar(Page page, XElement target, XElement donor, decimal min, decimal max)
    {
        Require(CanAddBar(target, donor), "所选读数和横条模板不兼容。");
        var old = MatchMask(page.Compiled.Body, target);
        var model = MatchMask(page.Compiled.Body, donor);
        var modelLabels = Blocks("Labe", model.Body);
        var bar = Blocks("BrTr", model.Body).Single();
        Require(modelLabels.Count == 2 && Blocks("Digi", model.Body).Count == 1,
            "横条模板必须带一个数字和两个刻度。");
        var digit = Blocks("Digi", old.Body).Single();
        Require(digit.Start + digit.Length == old.Body.Length, "选中的控件含额外的编译资源。");
        var modelDigit = Blocks("Digi", model.Body).Single().Body;
        var gauge = new XElement(donor);
        gauge.SetAttributeValue("i", MaskId(target));
        foreach (var name in new[] { "XPOS", "YPOS", "ORDINE" }) Set(gauge, name, Get(target, name));
        Axis(gauge).ReplaceWith(new XElement(Axis(target)));
        var gaugeDigit = Children(gauge, "Digit").Single();
        var originalDigit = Children(target, "Digit").Single();
        foreach (var name in new[] { "WIDTH", "XPOS", "XPOS_FW" }) Set(gaugeDigit, name, Get(originalDigit, name));

        int dx = Int(target, "XPOS") - Int(donor, "XPOS"), dy = Int(target, "YPOS") - Int(donor, "YPOS");
        string newDigit = digit.Body;
        foreach (var name in new[] { "YPOS", "UDM_YPOS", "LB_YPOS" })
            newDigit = Put(newDigit, name, Int32.Parse(Field(modelDigit, name), Invariant) + dy);
        string newBar = bar.Body;
        foreach (var name in new[] { "FID", "idf", "typ", "dev_serial", "UDM_ID" })
            newBar = Put(newBar, name, Field(digit.Body, name));
        newBar = Shift(newBar, dx, new[] { "XPOS", "XStart1", "XStart2", "XEnd1", "XEnd2" });
        newBar = Shift(newBar, dy, new[] { "YPOS", "YStart1", "YStart2", "YEnd1", "YEnd2" });
        string newMask = old.Body.Substring(0, digit.Start) + Pack("Digi", newDigit);
        foreach (var label in modelLabels)
            newMask += Pack("Labe", Shift(Shift(label.Body, dx, new[] { "XPOS" }), dy, new[] { "YPOS" }));
        newMask += Pack("BrTr", newBar);
        target.ReplaceWith(gauge);
        page.Compiled.Body = Swap(page.Compiled.Body, old, Pack("Mask", newMask));
        SetBar(page, gauge, min, max);
    }

    private static string Shift(string body, int offset, IEnumerable<string> names)
    {
        foreach (var name in names) body = Put(body, name, Int32.Parse(Field(body, name), Invariant) + offset);
        return body;
    }

    private static string ShiftItems(string body, int dx, int dy)
    {
        string header = Regex.Match(body, @"\A(?:M_[^\r\n]+\r\n){4}").Value;
        Require(header.Length > 0, "不支持移动此类控件。");
        var items = new List<Tuple<string, Block>>();
        foreach (var kind in new[] { "Digi", "Labe", "Icon", "BrTr" })
            items.AddRange(Blocks(kind, body).Select(block => Tuple.Create(kind, block)));
        Require(items.Count > 0 && header.Length + items.Sum(i => i.Item2.Length) == body.Length,
            "只支持拖动数字、横条和状态图标。");
        string result = Shift(Shift(header, dx, new[] { "M_XPOS" }), dy, new[] { "M_YPOS" });
        foreach (var item in items.OrderBy(i => i.Item2.Start))
        {
            string part = item.Item2.Body;
            var x = new[] { "XPOS", "UDM_XPOS", "LB_XPOS", "XStart1", "XStart2", "XEnd1", "XEnd2" };
            var y = new[] { "YPOS", "UDM_YPOS", "LB_YPOS", "YStart1", "YStart2", "YEnd1", "YEnd2" };
            result += Pack(item.Item1, Shift(Shift(part, dx, x.Where(n => Field(part, n).Length > 0)),
                dy, y.Where(n => Field(part, n).Length > 0)));
        }
        return result;
    }

    internal void MoveGauge(Page page, XElement mask, int x, int y)
    {
        var old = MatchMask(page.Compiled.Body, mask);
        string moved = ShiftItems(old.Body, x - Int(mask, "XPOS"), y - Int(mask, "YPOS"));
        Set(mask, "XPOS", x);
        Set(mask, "YPOS", y);
        page.Compiled.Body = Swap(page.Compiled.Body, old, Pack("Mask", moved));
        page.ChangedMasks[MaskId(mask)] = mask.ToString();
    }

    private static Block MatchIcon(Block mask, XElement icon)
    {
        return Blocks("Icon", mask.Body).Single(b =>
            Field(b.Body, "XPOS") == (Int(icon.Parent, "XPOS") + Int(icon, "XPOS")).ToString(Invariant) &&
            Field(b.Body, "YPOS") == (Int(icon.Parent, "YPOS") + Int(icon, "YPOS")).ToString(Invariant) &&
            Field(b.Body, "WIDTH") == Get(icon, "WIDTH") && Field(b.Body, "HEIGHT") == Get(icon, "HEIGHT"));
    }

    internal static string IconFile(Page page, XElement icon, bool active)
    {
        return Field(MatchIcon(MatchMask(page.Compiled.Body, icon.Parent), icon).Body,
            active ? "ICO_PATH_1" : "ICO_PATH_0");
    }

    internal void MoveIcon(Page page, XElement icon, int x, int y)
    {
        var mask = icon.Parent;
        var old = MatchMask(page.Compiled.Body, mask);
        var block = MatchIcon(old, icon);
        int localX = x - Int(mask, "XPOS"), localY = y - Int(mask, "YPOS");
        var moved = Put(Put(block.Body, "XPOS", x), "YPOS", y);
        SetIconPosition(icon, localX, localY);
        page.Compiled.Body = Swap(page.Compiled.Body, old, Pack("Mask", Swap(old.Body, block, Pack("Icon", moved))));
        page.ChangedMasks[MaskId(mask)] = mask.ToString();
    }

    internal XElement Duplicate(Page sourcePage, XElement sourceItem, Page targetPage, int x, int y)
    {
        bool iconOnly = Kind(sourceItem, "AiM_Icona");
        var original = iconOnly ? sourceItem.Parent : sourceItem;
        var originalBlock = MatchMask(sourcePage.Compiled.Body, original);
        var copy = new XElement(original);
        string body = originalBlock.Body;
        if (iconOnly)
        {
            var iconBlock = MatchIcon(originalBlock, sourceItem);
            string axisId = Get(sourceItem, "AXIS_REF");
            copy.Elements("e").Where(n => (string)n.Attribute("i") != (string)sourceItem.Attribute("i") &&
                !(Kind(n, "Axis") && (string)n.Attribute("i") == axisId)).Remove();
            var copiedIcon = Children(copy, "AiM_Icona").Single();
            int left = Int(original, "XPOS") + Int(sourceItem, "XPOS");
            int top = Int(original, "YPOS") + Int(sourceItem, "YPOS");
            Set(copy, "XPOS", left);
            Set(copy, "YPOS", top);
            Set(copy, "WIDTH", Int(sourceItem, "WIDTH"));
            Set(copy, "HEIGHT", Int(sourceItem, "HEIGHT"));
            SetIconPosition(copiedIcon, 0, 0);
            body = Regex.Match(body, @"\A(?:M_[^\r\n]+\r\n){4}").Value;
            body = Put(Put(Put(Put(body, "M_XPOS", left), "M_YPOS", top), "M_WIDTH", Get(copy, "WIDTH")), "M_HEIGHT", Get(copy, "HEIGHT"));
            body += Pack("Icon", iconBlock.Body);
        }
        body = ShiftItems(body, x - Int(copy, "XPOS"), y - Int(copy, "YPOS"));
        Set(copy, "XPOS", x);
        Set(copy, "YPOS", y);
        int index = targetPage.Masks.Select(n => Int(n, "ORDINE")).DefaultIfEmpty(0).Max() + 1;
        string id = "md." + index.ToString("00", Invariant);
        while (targetPage.Masks.Any(n => MaskId(n) == id)) id = "md." + (++index).ToString("00", Invariant);
        Set(copy, "ORDINE", index);
        copy.SetAttributeValue("i", id);
        targetPage.Node.Add(copy);
        targetPage.Compiled.Body += Pack("Mask", body);
        targetPage.NewMasks.Add(id);
        targetPage.ChangedMasks[id] = copy.ToString();
        return copy;
    }

    private static void SetIconPosition(XElement icon, int x, int y)
    {
        int dx = x - Int(icon, "XPOS"), dy = y - Int(icon, "YPOS");
        var hitBox = Get(icon, "LINES_X_HOT_MOUSE");
        if (hitBox.Length > 0)
            Set(icon, "LINES_X_HOT_MOUSE", String.Join(",", hitBox.Split(',').Select((value, i) =>
                (Int32.Parse(value, Invariant) + (i % 2 == 0 ? dx : dy)).ToString(Invariant))));
        foreach (var name in new[] { "XPOS", "XPOS_FW" }) Set(icon, name, x);
        foreach (var name in new[] { "YPOS", "YPOS_FW" }) Set(icon, name, y);
    }

    internal void SetBar(Page page, XElement mask, decimal min, decimal max, string color = null)
    {
        Require(IsEditableBar(mask) && min < max, "横条须有两个可调整的刻度，且上限必须大于下限。");
        var old = MatchMask(page.Compiled.Body, mask);
        var bar = Blocks("BrTr", old.Body).Single();
        var labels = Blocks("Labe", old.Body);
        Require(labels.Count == 2, "此横条的编译刻度布局不受支持。");
        string newBar = Put(Put(bar.Body, "VAL_SCALA_0", min), "VAL_SCALA_1", max);
        if (color != null) newBar = Put(newBar, "COL", color);
        string newBody = Swap(old.Body, bar, Pack("BrTr", newBar));
        newBody = Swap(newBody, labels[1], Pack("Labe", Put(labels[1].Body, "TEXT", max)));
        newBody = Swap(newBody, labels[0], Pack("Labe", Put(labels[0].Body, "TEXT", min)));
        var ends = Ends(mask);
        Set(ends[0], "VAL_SCALA", min);
        Set(ends[1], "VAL_SCALA", max);
        if (color != null) Set(Bar(mask), "COL", color);
        page.Compiled.Body = Swap(page.Compiled.Body, old, Pack("Mask", newBody));
        page.ChangedMasks[MaskId(mask)] = mask.ToString();
    }

    internal void Save(string target)
    {
        target = Path.GetFullPath(target);
        Require(!File.Exists(target), "请用新的文件名保存副本。");
        var kept = Pages.Where(p => !p.Removed).ToArray();
        var config = kept.FirstOrDefault();
        Require(config != null, "至少保留一个页面。");
        string newXml = rawLayout;
        string compiled = "";
        for (int i = 0; i < kept.Length; i++)
        {
            var page = kept[i];
            int order = i + 1;
            string xmlKey = "<e c=\"GPageParam\" i=\"" + Regex.Escape(page.Id) + "\">.*?\r?\n      </e>";
            newXml = ReplaceUnique(newXml, xmlKey, match => UpdatePageXml(match.Value, page, order));
            string body = page.Compiled.Body;
            if (order != page.OriginalOrder && page.Name == "页面 " + page.OriginalOrder)
                body = Put(body, "NAME", Encode("页面 " + order));
            compiled += Pack("Page", body);
        }
        foreach (var page in Pages.Where(p => p.Removed))
            newXml = ReplaceUnique(newXml, "      <e c=\"GPageParam\" i=\"" + Regex.Escape(page.Id) + "\">.*?\r?\n      </e>\r?\n", text => "");
        var owner = config.Node.Parent;
        string selected = Get(owner, "SCELTA_UTENTE");
        if (!kept.Any(p => p.Id == selected))
            newXml = ReplaceUnique(newXml, "(?m)^      <p n=\"SCELTA_UTENTE\">[^<]*</p>",
                text => "      <p n=\"SCELTA_UTENTE\">" + config.Id + "</p>");
        XDocument.Parse(newXml);
        string newDisplay = Swap(rawDisplay, display, Pack("OVL1", compiled));
        Blocks("Page", Blocks("OVL1", newDisplay).Single().Body);

        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var input = File.OpenRead(source))
            using (var sha = SHA256.Create())
            {
                Require(sourceHash.SequenceEqual(sha.ComputeHash(input)), "源文件已变化，请重新打开。");
                input.Position = 0;
                using (var original = new ZipArchive(input, ZipArchiveMode.Read))
                using (var destination = new FileStream(temp, FileMode.CreateNew))
                using (var zip = new ZipArchive(destination, ZipArchiveMode.Create))
                {
                    foreach (var entry in original.Entries)
                    {
                        var output = zip.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                        output.LastWriteTime = entry.LastWriteTime;
                        using (var stream = output.Open())
                        {
                            if (entry.FullName == layoutPath) Write(stream, Utf8.GetBytes(newXml));
                            else if (entry.FullName == displayPath) Write(stream, Bytes.GetBytes(newDisplay));
                            else if (entry.FullName == profilePath) Write(stream, RenameProfile(Read(entry), Path.GetFileNameWithoutExtension(target)));
                            else using (var read = entry.Open()) read.CopyTo(stream);
                        }
                    }
                }
            }
            var result = new DisplayPackage(temp);
            Require(result.Pages.Count == kept.Length, "保存后页面数校验失败。");
            File.Move(temp, target);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private static string UpdatePageXml(string text, Page page, int order)
    {
        foreach (var edit in page.ChangedMasks)
        {
            string node = edit.Value.Replace("\r\n", "\n").Replace("\n", "\n        ");
            if (page.NewMasks.Contains(edit.Key))
            {
                int end = text.LastIndexOf("      </e>", StringComparison.Ordinal);
                text = text.Insert(end, "        " + node + "\n");
                continue;
            }
            text = ReplaceUnique(text, "<e c=\"GMaskParam\" i=\"" + Regex.Escape(edit.Key) + "\">.*?\r?\n        </e>",
                old => node);
        }
        if (order == page.OriginalOrder) return text;
        text = ReplaceUnique(text, "(?m)^        <p n=\"ORDINE\">\\d+</p>",
            old => "        <p n=\"ORDINE\">" + order + "</p>");
        if (page.Name == "页面 " + page.OriginalOrder)
            text = ReplaceUnique(text, "(?m)^        <p n=\"PAGE_NAME\">[^<]*</p>",
                old => "        <p n=\"PAGE_NAME\">&#x9875;&#x9762; " + order + "</p>");
        return text;
    }

    private static string ReplaceUnique(string content, string pattern, MatchEvaluator transform)
    {
        var re = new Regex(pattern, RegexOptions.Singleline);
        Require(re.Matches(content).Count == 1, "配置文件中的修改位置不唯一。");
        return re.Replace(content, transform);
    }

    internal static byte[] Read(ZipArchiveEntry entry)
    {
        using (var data = entry.Open())
        using (var buffer = new MemoryStream()) { data.CopyTo(buffer); return buffer.ToArray(); }
    }

    private static void Write(Stream stream, byte[] bytes) { stream.Write(bytes, 0, bytes.Length); }

    private static byte[] RenameProfile(byte[] raw, string title)
    {
        string xml = Utf8.GetString(raw);
        var config = XDocument.Parse(xml).Root.Elements("e").Single(n => Kind(n, "Cfg"));
        string old = Get(config, "Name");
        string original = new XElement("p", new XAttribute("n", "Name"), old).ToString(SaveOptions.DisableFormatting);
        string updated = new XElement("p", new XAttribute("n", "Name"), title).ToString(SaveOptions.DisableFormatting);
        return Utf8.GetBytes(ReplaceUnique(xml, Regex.Escape(original), m => updated));
    }
}
