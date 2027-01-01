// Run from the repository root using dotnet run --file tools/package.cs
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Xml.Linq;

var version = XDocument.Load("ComicViewer.csproj").Descendants("Version").Single().Value;
var output = Path.GetFullPath("dist/v" + version);
Directory.CreateDirectory(output);
var checksums = new List<string>();
foreach (var rid in new[]{"win-x64","osx-arm64","osx-x64","linux-x64","linux-arm64"})
{
    var windows = rid.StartsWith("win");
    var mac = rid.StartsWith("osx");
    var source = Path.GetFullPath(".build/v"+version+"/" + rid);
    if (!args.Contains("--pack-only"))
    {
        var start = new ProcessStartInfo("dotnet"){
            ArgumentList = {"publish","ComicViewer.csproj","-c","Release","-r",rid,"--self-contained","true","-p:DebugType=None","-o",source}
        };
        using var build = Process.Start(start)!;
        build.WaitForExit();
        if (build.ExitCode != 0) return build.ExitCode;
    }
    if (!File.Exists(Path.Combine(source, windows?"ComicViewer.exe":"ComicViewer")))
        throw new FileNotFoundException(rid);
    var path = Path.Combine(output,$"ComicViewer-v{version}-{rid}"+(windows?".zip":".tar.gz"));
    using (var file = File.Create(path))
    {
        if (windows) ZipFile.CreateFromDirectory(source,file,CompressionLevel.Fastest,true);
        else
        {
            using var gzip = new GZipStream(file,CompressionLevel.Fastest);
            using var tar = new TarWriter(gzip);
            void Write(string name,Stream data,bool executable=false)
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile,name){
                    Mode=(UnixFileMode)(executable?493:420), // 0755 or 0644
                    DataStream=data
                };
                tar.WriteEntry(entry);
            }
            if(mac)
            {
                var plist = new XDocument(new XElement("plist",new XAttribute("version","1.0"),
                    new XElement("dict",new Dictionary<string,string>{
                        ["CFBundleName"]="ComicViewer",["CFBundleExecutable"]="ComicViewer",
                        ["CFBundleIconFile"]="ComicViewer.icns",
                        ["CFBundleIdentifier"]="io.github.nitrocatgames.comicviewer",
                        ["CFBundlePackageType"]="APPL",["CFBundleVersion"]=version,
                        ["CFBundleShortVersionString"]=version
                    }.Select(pair=>new[]{new XElement("key",pair.Key),new XElement("string",pair.Value)}),
                    new XElement("key","NSHighResolutionCapable"),new XElement("true"))));
                using var stream = new MemoryStream();
                plist.Save(stream);
                stream.Position=0;
                Write("ComicViewer.app/Contents/Info.plist",stream);
                using var icon=File.OpenRead("Assets/ComicViewer.icns");
                Write("ComicViewer.app/Contents/Resources/ComicViewer.icns",icon);
            }
            else
            {
                using var icon=File.OpenRead("Assets/ComicViewer.png");
                Write("ComicViewer/ComicViewer.png",icon);
            }
            foreach(var item in Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories))
            {
                var name=Path.GetRelativePath(source,item).Replace('\\','/');
                using var data=File.OpenRead(item);
                Write((mac?"ComicViewer.app/Contents/MacOS/":"ComicViewer/")+name,data,
                    name is "ComicViewer" or "createdump" || name.EndsWith(".dylib") || name.EndsWith(".so"));
            }
        }
    }
    using var archive=File.OpenRead(path);
    checksums.Add(Convert.ToHexStringLower(SHA256.HashData(archive))+"  "+Path.GetFileName(path));
    Console.WriteLine(checksums.Last());
}
File.WriteAllLines(Path.Combine(output,"SHA256SUMS.txt"),checksums);
return 0;
