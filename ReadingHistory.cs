using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using System.Web;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ComicViewer;

public partial class Reader
{
    sealed record Bookmark(string Title,string EpisodeUrl,string EpisodeTitle,int Page,
        bool RightToLeft,int[] Previous,int[] Singles,DateTimeOffset Updated);

    readonly Dictionary<string,Bookmark> bookmarks=new();
    string? activeSeries;
    Bookmark? pendingResume;
    string? historyPath;

    internal void ResumeLast(){
        historyPath=Path.Combine(Path.GetDirectoryName(favoritesPath)!,"reading-history.json");
        try{
            if(!File.Exists(historyPath))return;
            LoadHistory(historyPath);
            if(Recent.FirstOrDefault().Key is {} url)Resume(url);
        }catch(Exception ex){
            historyPath=null;
            status.Text="읽기 기록을 열 수 없어 원본을 보존합니다.\n"+ex.Message;
        }
    }

    IEnumerable<KeyValuePair<string,Bookmark>> Recent=>bookmarks.OrderByDescending(p=>p.Value.Updated);

    void LoadHistory(string path){
        var saved=JsonSerializer.Deserialize<Dictionary<string,Bookmark>>(File.ReadAllText(path))
            ??throw new InvalidDataException();
        foreach(var (url,mark) in saved){
            if(mark==null||mark.Page<0||mark.Previous==null||mark.Singles==null||
               !Uri.TryCreate(url,UriKind.Absolute,out var root)||root.Scheme is not ("http" or "https" or "file")||
               !Uri.TryCreate(mark.EpisodeUrl,UriKind.Absolute,out _))continue;
            bookmarks[url]=mark;
        }
    }

    static Episode? FindEpisode(Episode[] list,Bookmark mark){
        var url=new Uri(mark.EpisodeUrl);
        var exact=list.FirstOrDefault(ep=>ep.Link==url);
        if(exact!=null)return exact;
        // The board can change search parameters when new episodes are posted.
        var id=HttpUtility.ParseQueryString(url.Query)["wr_id"];
        return string.IsNullOrEmpty(id)?null:list.FirstOrDefault(ep=>
            ep.Link.Authority==url.Authority && HttpUtility.ParseQueryString(ep.Link.Query)["wr_id"]==id);
    }

    void RestorePosition(Bookmark mark){
        start=mark.Page;
        rtl=mark.RightToLeft;
        direction.Content=rtl?"우 → 좌":"좌 → 우";
        foreach(var previous in mark.Previous)
            if(previous>=0&&previous<start)history.Push(previous);
        singlePages.UnionWith(mark.Singles);
    }

    void SavePosition(){
        if(activeSeries==null||historyPath==null||Current is not {} episode||length==0)return;
        bookmarks[activeSeries]=new(series.Text??activeSeries,episode.Link.AbsoluteUri,
            episode.Title,start,rtl,history.Reverse().ToArray(),singlePages.ToArray(),DateTimeOffset.UtcNow);
        var tmp=historyPath+"."+Guid.NewGuid()+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(historyPath)!);
            File.WriteAllText(tmp,JsonSerializer.Serialize(bookmarks));
            File.Move(tmp,historyPath,true);
        }catch(Exception ex){
            position.Text="읽기 기록 저장 실패 · "+ex.Message;
        }
    }

    void Resume(string url){
        address.Text=Uri.TryCreate(url,UriKind.Absolute,out var uri)&&uri.IsFile?uri.LocalPath:url;
        Open(this,new RoutedEventArgs());
    }

    void ShowRecent(object? sender,RoutedEventArgs e){
        var menu=new ContextMenu{Placement=PlacementMode.Bottom,MaxHeight=430,MinWidth=260};
        if(bookmarks.Count==0)
            menu.Items.Add(new MenuItem{Header="아직 읽은 작품이 없습니다",IsEnabled=false});
        foreach(var (url,mark) in Recent){
            var label=new StackPanel{Width=320,Spacing=3};
            label.Children.Add(new TextBlock{Text=mark.Title,TextWrapping=TextWrapping.Wrap});
            label.Children.Add(new TextBlock{Text=$"{mark.Page+1}쪽  ·  {mark.EpisodeTitle}",
                Foreground=Brushes.LightSteelBlue,FontSize=12,TextWrapping=TextWrapping.Wrap});
            var item=new MenuItem{Header=label};
            item.Click+=(_,_)=>Resume(url);
            menu.Items.Add(item);
        }
        menu.Open(recentButton);
    }

    bool TestHistory(){
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            historyPath=path;
            activeSeries=Site.Example;
            SavePosition();
            var other=new Reader();
            other.LoadHistory(path);
            var mark=other.bookmarks[activeSeries];
            other.RestorePosition(mark);
            return other.start==1 && other.history.Peek()==0 && other.singlePages.Contains(0)
                && other.rtl==rtl && FindEpisode(new[]{Current!},mark)==Current;
        }finally{
            historyPath=activeSeries=null;
            File.Delete(path);
        }
    }
}
