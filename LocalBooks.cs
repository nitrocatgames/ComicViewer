using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ComicViewer;

static class LocalBooks
{
    static readonly HashSet<string> Extensions=new(StringComparer.OrdinalIgnoreCase){
        ".jpg",".jpeg",".png",".webp",".bmp",".gif"
    };
    static readonly StringComparer Natural=StringComparer.Create(CultureInfo.InvariantCulture,
        CompareOptions.NumericOrdering|CompareOptions.IgnoreCase);
    static readonly EnumerationOptions Options=new(){
        AttributesToSkip=FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint,
        IgnoreInaccessible=true
    };

    public static Uri Location(string path)=>new(Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)));
    public static string Title(Uri root)=>new DirectoryInfo(root.LocalPath).Name;

    static IEnumerable<string> Images(string folder,CancellationToken ct){
        foreach(var file in Directory.EnumerateFiles(folder,"*",Options)){
            ct.ThrowIfCancellationRequested();
            if(Extensions.Contains(Path.GetExtension(file)))yield return file;
        }
    }

    public static Episode[] List(Uri root,CancellationToken ct){
        string folder=root.LocalPath;
        if(!Directory.Exists(folder))throw new DirectoryNotFoundException("폴더를 찾을 수 없습니다. 저장 위치를 확인하세요.");
        var result=new List<Episode>();
        void Visit(string path,int depth){
            ct.ThrowIfCancellationRequested();
            if(Images(path,ct).Any())
                result.Add(new(depth==0?Title(root):Path.GetRelativePath(folder,path),Location(path)));
            if(depth==3)return;
            foreach(var child in Directory.EnumerateDirectories(path,"*",Options)
                .OrderBy(Path.GetFileName,Natural).ThenBy(p=>p,StringComparer.Ordinal))
                Visit(child,depth+1);
        }
        Visit(folder,0);
        if(result.Count==0)throw new InvalidDataException("읽을 수 있는 이미지가 없습니다. JPG, PNG, WebP, BMP 또는 GIF 파일이 있는 폴더를 선택하세요.");
        return result.ToArray();
    }

    public static Page[] Pages(Episode episode,CancellationToken ct){
        var pages=Images(episode.Link.LocalPath,ct)
            .OrderBy(Path.GetFileName,Natural).ThenBy(p=>p,StringComparer.Ordinal)
            .Select(path=>new Page(Location(path),null)).ToArray();
        if(pages.Length==0)throw new InvalidDataException("회차에 이미지가 없습니다. 새로고침을 눌러 주세요.");
        return pages;
    }
}

public partial class Reader
{
    async Task TestLocalBooks(){
        var root=Directory.CreateTempSubdirectory("ComicViewer-");
        try{
            var folder=Directory.CreateDirectory(Path.Combine(root.FullName,"테스트 #1"));
            foreach(var chapter in new[]{"10화","2화","1화"}){
                var dir=folder.CreateSubdirectory(chapter);
                foreach(var file in new[]{"10.PNG","2.png","1.png"}){
                    using var png=AssetLoader.Open(new Uri("avares://ComicViewer/Assets/ComicViewer.png"));
                    using var target=File.Create(Path.Combine(dir.FullName,file));
                    png.CopyTo(target);
                }
            }
            async Task Check(Reader reader,int index,int page,int size){
                for(int i=0;i<300&&reader.busy;i++)await Task.Delay(10);
                if(reader.busy||reader.episodes.SelectedIndex!=index||reader.start!=page||
                    reader.length!=size||reader.save.IsEnabled)
                    throw new Exception($"Local reading failed: {reader.status.Text}");
            }
            var path=Path.Combine(root.FullName,"favorites.json");
            var first=new Reader(path);
            first.ResumeLast();
            first.address.Text=folder.FullName;
            first.Open(null,new RoutedEventArgs());
            await Check(first,0,0,2);
            if(first.items[1].Title!="2화"||Path.GetFileName(first.pages[1].Source.LocalPath)!="2.png")
                throw new Exception("Natural ordering");
            first.episodes.SelectedIndex=1;
            await Check(first,1,0,2);
            first.MovePage(true);
            await Check(first,1,2,1);
            var restored=new Reader(path);
            restored.ResumeLast();
            await Check(restored,1,2,1);
            restored.MovePage(true);
            await Check(restored,2,0,2);
            restored.address.Text=Path.Combine(folder.FullName,"1화");
            restored.Open(null,new RoutedEventArgs());
            await Check(restored,0,0,2);
            if(restored.items.Length!=1)throw new Exception("Single folder");
            first.ClearCache();
            restored.ClearCache();
            Console.WriteLine("Local folders, natural ordering and resume passed");
        }finally{root.Delete(true);}
    }

    async void OpenFolder(object? sender,RoutedEventArgs e){
        try{
            var folders=await StorageProvider.OpenFolderPickerAsync(new(){Title="만화 작품 또는 회차 폴더 열기"});
            if(folders.FirstOrDefault() is not {} folder)return;
            using(folder){
                if(folder.TryGetLocalPath() is not {} path)throw new IOException("로컬 폴더를 선택하세요.");
                address.Text=path;
                Open(sender,e);
            }
        }catch(Exception ex){position.Text=ex.Message;}
    }
}
