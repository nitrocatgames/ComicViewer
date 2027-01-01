using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;

using Avalonia.Layout;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
namespace ComicViewer;

public partial class Reader:Window
{
    public Reader():this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ComicViewer","favorites.json")){}
    Reader(string path){
        favoritesPath=path;
        InitializeComponent();
        address.PropertyChanged+=(_,change)=>{
            if(change.Property==TextBox.TextProperty)RefreshStar();
        };
        AddHandler(KeyDownEvent,Keys,RoutingStrategies.Tunnel);
        PropertyChanged+=(_,change)=>{
            if(change.Property==WindowStateProperty && fullscreen && WindowState!=WindowState.FullScreen && WindowState!=WindowState.Minimized)
                SetChrome(false);
        };
        LoadFavorites();
        address.Text=Site.Example;
        address.SelectAll();
        Activated+=(_,_)=>{if(fullscreen)canvas.Focus();};
        Closed+=(_,_)=>{reading.Cancel();saving?.Cancel();ClearCache();};
    }
    Episode[] items=Array.Empty<Episode>();
    Page[] pages=Array.Empty<Page>();
    CancellationTokenSource reading=new();
    CancellationTokenSource? saving;
    bool rtl=true,busy;
    int start,length;
    readonly Stack<int> history=new();
    readonly HashSet<int> widePages=new();
    readonly HashSet<int> singlePages=new();
    WindowState previousState;
    bool previousSide;
    bool fullscreen;
    readonly Dictionary<int,Bitmap> cache=new();
    Episode? Current=>episodes.SelectedItem as Episode;

    async Task Run(Func<CancellationToken,Task> work){
        reading.Cancel();
        reading=new();
        var token=reading.Token;
        busy=true;
        pageMode.IsEnabled=false;
        pageMode.Content="1장 보기";
        spread.Children.Clear();
        position.Text="";
        status.Text="불러오는 중…";
        try{await work(token);}
        catch(Exception ex){
            if(!token.IsCancellationRequested)status.Text=ex.Message+"\n새로고침으로 다시 시도하세요.";
        }
        finally{if(!token.IsCancellationRequested) busy=false;}
    }
    async void Open(object? sender,RoutedEventArgs e){
        activeSeries=null;
        pendingResume=null;
        side.IsVisible=true;
        episodes.ItemsSource=null;
        items=Array.Empty<Episode>();
        save.IsEnabled=saving!=null;
        count.Text="";
        series.Text="작품 목록";
        ClearCache();
        await Run(async ct=>{
            var root=AddressUri()??throw new InvalidDataException("작품 주소나 폴더의 전체 경로를 입력하세요.");
            var title=root.IsFile?LocalBooks.Title(root):Site.Name(root);
            var result=root.IsFile?await Task.Run(()=>LocalBooks.List(root,ct),ct)
                :await Site.List(root,ct,name=>title=name);
            ct.ThrowIfCancellationRequested();
            items=result;
            activeSeries=root.AbsoluteUri;
            series.Text=title;
            RememberTitle(root,title);
            count.Text=root.IsFile?$"로컬 폴더  ·  {items.Length}개":$"회차 {items.Length}개    ·    오래된 순";
            episodes.ItemsSource=items;
            save.IsEnabled=!root.IsFile||saving!=null;
            status.Text="왼쪽에서 읽을 회차를 선택하세요.";
            canvas.Focus();
            if(bookmarks.TryGetValue(activeSeries,out var mark)){
                var match=FindEpisode(items,mark);
                if(match!=null){
                    pendingResume=mark;
                    episodes.SelectedItem=match;
                }else status.Text="마지막으로 읽은 회차가 목록에 없습니다. 다른 회차를 선택하세요.";
            }else if(root.IsFile)episodes.SelectedIndex=0;
        });
    }
    void Choose(object? sender,SelectionChangedEventArgs e){
        if(Current is not {} episode)return;
        episodes.ScrollIntoView(episode);
        history.Clear();
        widePages.Clear();
        singlePages.Clear();
        ClearCache();
        pages=Array.Empty<Page>();
        start=length=0;
        if(pendingResume is {} mark){
            RestorePosition(mark);
            pendingResume=null;
        }
        ShowPages();
    }
    static Bitmap Decode(byte[] data){
        using var stream=new MemoryStream(data);
        return new Bitmap(stream);
    }
    void ClearCache(){
        spread.Children.Clear();
        foreach(var bitmap in cache.Values)bitmap.Dispose();
        cache.Clear();
    }
    static bool Wide(Bitmap image)=>image.PixelSize.Width>image.PixelSize.Height;
    async void ShowPages(){
        if(Current is not {} episode)return;
        length=0;
        await Run(async ct=>{
            if(pages.Length==0){
                var result=episode.Link.IsFile?await Task.Run(()=>LocalBooks.Pages(episode,ct),ct)
                    :await Site.Pages(episode,ct);
                ct.ThrowIfCancellationRequested();
                pages=result;
                if(start>=pages.Length){
                    start=pages.Length-1;
                    while(history.TryPeek(out var prior)&&prior>=start)history.Pop();
                }
            }
            async Task<Bitmap> Load(int i){
                if(cache.TryGetValue(i,out var image))return image;
                var data=episode.Link.IsFile?await File.ReadAllBytesAsync(pages[i].Source.LocalPath,ct)
                    :await Site.Read(pages[i],episode.Link,ct);
                image=await Task.Run(()=>Decode(data),ct);
                if(ct.IsCancellationRequested){image.Dispose();ct.ThrowIfCancellationRequested();}
                return cache[i]=image;
            }
            foreach(var key in cache.Keys.Where(k=>Math.Abs(k-start)>2).ToArray()) {cache[key].Dispose();cache.Remove(key);}
            if(Wide(await Load(start))) widePages.Add(start);
            if(!Single(start)&&start+1<pages.Length&&Wide(await Load(start+1)))
                widePages.Add(start+1);
            ct.ThrowIfCancellationRequested();
            length=PageCount(start);
            pageMode.IsEnabled=CanPair(start);
            pageMode.Content=length==2?"1장 보기":"2장 보기";
            status.Text="";
            position.Text=$"{start+1}"+(length==2?$"–{start+2}":"")+$" / {pages.Length}   ·   {episode.Title}";
            Draw();
            SavePosition();
        });
    }
    bool Single(int i)=>singlePages.Contains(i)||widePages.Contains(i);
    bool CanPair(int i)=>i+1<pages.Length&&!widePages.Contains(i)&&!widePages.Contains(i+1);
    int PageCount(int i)=>CanPair(i)&&!singlePages.Contains(i)?2:1;

    void TogglePages(object? sender,RoutedEventArgs e){
        if(Current==null||busy||length==0||!CanPair(start))return;
        if(!singlePages.Add(start))singlePages.Remove(start);
        canvas.Focus();
        ShowPages();
    }
    void SetChrome(bool full){
        fullscreen=full;
        header.IsVisible=footer.IsVisible=!full;
        side.IsVisible=!full&&previousSide;
        Dispatcher.UIThread.Post(()=>canvas.Focus());
    }
    void Fullscreen(object? sender,RoutedEventArgs e){
        if(!fullscreen){
            previousSide=side.IsVisible;
            previousState=WindowState;
            SetChrome(true);
            WindowState=WindowState.FullScreen;
        }else{
            SetChrome(false);
            WindowState=previousState;
        }
    }
    void Draw(){
        spread.Children.Clear();
        for(int i=0;i<length;i++){
            var align=length==1?HorizontalAlignment.Center:i==0?HorizontalAlignment.Right:HorizontalAlignment.Left;
            spread.Children.Add(new Image{Source=cache[start+(rtl?length-1-i:i)],HorizontalAlignment=align});
        }
    }
    void MovePage(bool next){
        if(busy||length==0||Current==null)return;
        if(next && start+length>=pages.Length){
            if(episodes.SelectedIndex+1<items.Length) episodes.SelectedIndex++;
            else position.Text="마지막 페이지";
            return;
        }
        if(next){history.Push(start);start+=length;}
        else if(history.Count>0)start=history.Pop();
        else return;
        ShowPages();
    }
    void Retry(object? sender,RoutedEventArgs e){
        if(Current?.Link.IsFile==true&&activeSeries!=null)Resume(activeSeries);
        else if(Current==null)Open(sender,e);
        else{ClearCache();ShowPages();}
    }
    void Toggle(object? sender,RoutedEventArgs e)=>side.IsVisible=!side.IsVisible;
    void Flip(object? sender,RoutedEventArgs e){
        rtl=!rtl;
        direction.Content=rtl?"우 → 좌":"좌 → 우";
        if(Current!=null&&!busy&&length>0)Draw();
        if(Current!=null&&!busy&&length>0)SavePosition();
    }
    void LeftClick(object? sender,RoutedEventArgs e)=>MovePage(rtl);
    void RightClick(object? sender,RoutedEventArgs e)=>MovePage(!rtl);
    void Wheel(object? sender,PointerWheelEventArgs e)=>MovePage(e.Delta.Y<0);
    void Turn(object? sender,PointerReleasedEventArgs e){
        if(e.InitialPressMouseButton==MouseButton.Right){if(fullscreen)Fullscreen(sender,e);return;}
        if(e.InitialPressMouseButton!=MouseButton.Left)return;
        canvas.Focus();
        MovePage((e.GetPosition(canvas).X<canvas.Bounds.Width/2)==rtl);
    }
    void Keys(object? sender,KeyEventArgs e){
        if(e.Key==Key.F11 || (fullscreen&&e.Key==Key.Escape)){
            Fullscreen(sender,e);
            e.Handled=true;
            return;
        }
        if(fullscreen&&e.Key==Key.Tab){e.Handled=true;return;}
        if(!fullscreen&&address.IsKeyboardFocusWithin){
            if(e.Key==Key.Enter)Open(sender,e);
            else if(e.Key==Key.Escape)canvas.Focus();
            return;
        }
        switch(e.Key){
            case Key.V:
                TogglePages(sender,e);
                break;
            case Key.Tab:Toggle(sender,e);break;
            case Key.Left:MovePage(rtl);break;
            case Key.Right:MovePage(!rtl);break;
            case Key.Space:MovePage(true);break;
            default:return;
        }
        e.Handled=true;
    }

    static string Safe(string name){
        var s=new string(name.Select(c=>Path.GetInvalidFileNameChars().Contains(c)?'_':c).Take(65).ToArray()).TrimEnd(' ','.');
        return s.Length==0?"Comic":s;
    }
    async void Download(object? sender,RoutedEventArgs e){
        if(saving!=null){saving.Cancel();return;}
        var all=items;
        var name=Safe(series.Text??"Comic");
        var folders=await StorageProvider.OpenFolderPickerAsync(new(){Title="전체 회차 저장 위치"});
        if(folders.FirstOrDefault()?.TryGetLocalPath() is not {} selected)return;
        var folder=Path.Combine(selected,name);
        saving=new();
        var ct=saving.Token;
        save.Content="다운로드 취소";
        var errors=new List<string>();
        try{
            for(int i=0;i<all.Length;i++){
                var ep=all[i];
                var dir=Path.Combine(folder,$"{i+1:D3} {Safe(ep.Title)}");
                progress.Text=$"{i+1}/{all.Length}   {ep.Title}";
                try{
                    Directory.CreateDirectory(dir);
                    var files=await Site.Pages(ep,ct);
                    for(int j=0;j<files.Length;j++){
                        ct.ThrowIfCancellationRequested();
                        var stem=Path.Combine(dir,$"{j+1:D4}");
                        if(new[]{".jpg",".png",".webp",".gif"}.Any(ext=>File.Exists(stem+ext)))continue;
                        progress.Text=$"{i+1}/{all.Length}   {ep.Title}\n{j+1} / {files.Length}장";
                        var data=await Site.Read(files[j],ep.Link,ct);
                        var ext=data[0] switch{255=>".jpg",137=>".png",71=>".gif",_=>".webp"};
                        var tmp=stem+"."+Guid.NewGuid()+".part";
                        try{
                            await File.WriteAllBytesAsync(tmp,data,ct);
                            File.Move(tmp,stem+ext);
                        }finally{File.Delete(tmp);}
                        await Task.Delay(300,ct);
                    }
                }catch(Exception ex) when(!ct.IsCancellationRequested){errors.Add(ep.Title+" "+ex.Message);}
                ct.ThrowIfCancellationRequested();
            }
            progress.Text=errors.Count==0?$"{all.Length}개 회차 저장 완료":$"{errors.Count}개 회차 실패";
            if(errors.Count>0)status.Text=(string.Join("\n",errors.Take(10))+"\n같은 폴더에 다시 다운로드하면 이어받습니다.");
        }catch(OperationCanceledException){progress.Text="취소됨 · 같은 폴더에서 이어받기 가능";}
        catch(Exception ex){progress.Text=ex.Message;}
        finally{saving.Dispose();saving=null;save.Content="↓  전체 다운로드";save.IsEnabled=items.Length>0&&!items[0].Link.IsFile;}
    }

    internal async Task<int> Test(){
        try{
        Episode[] Rows(params (int id,string title)[] rows)=>Site.Parse(new Uri(Site.Example),
            string.Concat(rows.Select(row=>$"<button onclick=\"location.href='?wr_id={row.id}'\"><div class=\"episode-title\">{row.title}</div></button>"))).ToArray();
        var order=Site.ReadingOrder(new(){
            [2]=Rows((3,"단행본 번외편"),(2,"2화"),(1,"1화")),
            [1]=Rows((5,"2부 2화"),(4,"2부 1화"),(3,"단행본 번외편"))
        });
        if(!order.Select(ep=>ep.Title).SequenceEqual(new[]{"1화","2화","단행본 번외편","2부 1화","2부 2화"}))return 7;
        Console.WriteLine("Multi-page reverse order passed");
        var w=this;
        w.pages=new Page[9];
        w.widePages.Add(5);
        if(w.PageCount(0)!=2||w.PageCount(4)!=1||w.PageCount(5)!=1)return 1;
        w.singlePages.Add(0);
        if(w.PageCount(0)!=1||w.PageCount(1)!=2)return 2;
        w.singlePages.Add(6);
        if(w.PageCount(6)!=1||w.PageCount(7)!=2||w.PageCount(8)!=1)return 3;
        w.singlePages.Remove(6);
        if(w.PageCount(6)!=2||w.CanPair(5)||w.CanPair(4))return 4;

        var favoriteResult=TestFavorites();
        if(favoriteResult!=0)return 50+favoriteResult;
        w.singlePages.Clear();
        w.episodes.SelectionChanged-=w.Choose;
        w.episodes.ItemsSource=new[]{new Episode("1화",new Uri(Site.Example))};
        w.episodes.SelectedIndex=0;
        w.pages=new Page[3];
        for(int i=0;i<3;i++)w.cache[i]=new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(10,20));
        w.ShowPages();
        if(w.length!=2||((Image)spread.Children[1]).Source!=cache[0])return 6;
        void Press(Key key)=>canvas.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=key});
        Press(Key.F11);
        await Task.Delay(350);
        if(!fullscreen||header.IsVisible||!canvas.IsFocused)return 8;
        Press(Key.V);
        if(length!=1)return 9;
        Press(Key.Left);
        if(start!=1||length!=2)return 10;
        if(!TestHistory())return 13;
        Press(Key.Right);
        if(start!=0||length!=1)return 11;
        Press(Key.Escape);
        await Task.Delay(250);
        if(fullscreen||!footer.IsVisible)return 12;
        episodes.SelectionChanged+=Choose;
        await TestLocalBooks();
        return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 99;}
    }
}
