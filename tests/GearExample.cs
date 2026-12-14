// Synthetic data for the file reader only. These fragments are NOT a device configuration.
using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

internal static class GearExample {
    static void Check(bool ok, string what) { if(!ok) throw new Exception(what); }
    static string Block(string tag, string data) {
        int sum = 23;
        foreach(char c in data) sum=(sum+c)&65535;
        return "<h"+tag+(data.Length+2).ToString("D10")+"a>\r\n"+data+"<"+tag+sum.ToString("D6")+">\r\n";
    }
    static void Put(ZipArchive archive,string path,string value) {
        using(var writer=new StreamWriter(archive.CreateEntry(path).Open(),new UTF8Encoding(false))) writer.Write(value);
    }
    static string Prop(string key, object value) { return "<p n=\""+key+"\">"+value+"</p>"; }
    static void Fixture(string name, bool mismatch) {
        using(var archive=ZipFile.Open(name,ZipArchiveMode.Create)) {
            string rows="", codes="idf=77|\r\ncvt=4|\r\n", layout="<root>";
            for(int k=-1;k<=6;k++) {
                string slot=(k+1).ToString(), label=k<1?"X":k==6?"F":k.ToString();
                rows+="<e c=\"CodiceConv\" i=\""+slot+"\">"+Prop("CodConvValIn",k)+Prop("CodConvValOut",label)+"</e>";
                codes+="p"+slot+"="+k+"|\r\nc"+slot+"="+(mismatch&&k==0?"Z":label)+"|\r\n";
            }
            Put(archive,"demo/demo.aimcfg","<r><e c=\"Cfg\"><e c=\"Canale\">"+Prop("FID",9)+Prop("IDFis",77)+Prop("FwChTyp",1)+
                Prop("LabelLongName","Gear")+"<e c=\"SENS\"><e c=\"ConvFunc\" i=\"code\">"+rows+"</e></e></e></e></r>");
            Put(archive,"demo/mchs.cff",Block("CHSF",Block("MAT ",Block("SENS",codes))));
            foreach(string page in new[]{"DAILY","SPORT","STATUS","TYRES"}) {
                layout+="<e c=\"GPageParam\">"+Prop("PAGE_NAME",page);
                if(page!="TYRES") layout+="<e c=\"Axis\" i=\"g\">"+Prop("FORMAT","gear")+Prop("idf",77)+Prop("fid",9)+Prop("typ",1)+Prop("isEncodedValue",1)+"</e><e c=\"Digit\">"+Prop("AXIS_REF","g")+"</e>";
                layout+="</e>";
            }
            Put(archive,"demo/Overlay2_20260101_000000/overlay.ov3.xml",layout+"</root>");
            Put(archive,"demo/keep.txt","untouched");
        }
    }
    static void Main(string[] args) {
        string dir=args[0], input=Path.Combine(dir,"fixture.zconf2"), bad=Path.Combine(dir,"bad.zconf2");
        Fixture(input,false);Fixture(bad,true);
        var before=File.ReadAllBytes(input);
        foreach(int n in new[]{5,6}) {
            string dest=Path.Combine(dir,n==5?"five.zconf2":"six.zconf2");
            GearProfile.Save(input,dest,n);
            var p=GearProfile.Open(dest);
            Check(p.Pages.Select(t=>t.Name).SequenceEqual(new[]{"DAILY","SPORT","STATUS"}),"page filter");
            Check(p.Current[-1]=="R"&&p.Current[0]=="N","R and N");
            for(int i=1;i<=n;i++) Check(p.Current[i]==i.ToString(),"forward");
            Check(p.Current[6]==(n==5?"F":"6"),"sixth label");
            using(var z=ZipFile.OpenRead(dest))
            using(var r=new StreamReader(z.GetEntry("demo/keep.txt").Open())) Check(r.ReadToEnd()=="untouched","unrelated data");
            bool blocked=false;
            try{ GearProfile.Save(input,dest,n); }catch(IOException){blocked=true;}
            Check(blocked,"overwrite guard");
        }
        bool rejected=false;
        try { GearProfile.Open(bad); } catch(InvalidDataException){rejected=true;}
        Check(rejected,"conflicting labels");
        Check(before.SequenceEqual(File.ReadAllBytes(input)),"source changed");
        Console.WriteLine("PASS gear mapping, three pages, spare row, mismatched input and overwrite guard");
    }
}