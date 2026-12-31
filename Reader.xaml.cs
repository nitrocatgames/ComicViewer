using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

public partial class Reader:Window
{
    [STAThread]
    public static int Main(string[] args){
        if(args.Contains("--test-favorites"))return TestFavorites();
        if(args.Contains("--test-layout"))return TestLayout();
        if(args.Contains("--test-focus"))return TestFocus();
        if(args.Contains("--test")) return Test();
        return new Application().Run(new Reader());
    }
    public Reader():this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ComicViewer","favorites.json")){}
    Reader(string path){
        favoritesPath=path;
        InitializeComponent();
        LoadFavorites();
        address.Text=Site.Example;
        address.SelectAll();
        Activated+=(_,_)=>{if(fullscreen)canvas.Focus();};
        Closed+=(_,_)=>{reading.Cancel();saving?.Cancel();};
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
    Visibility previousSide;
    bool fullscreen;
    readonly Dictionary<int,BitmapImage> cache=new();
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
    async void Open(object sender,RoutedEventArgs e){
        side.Visibility=Visibility.Visible;
        episodes.ItemsSource=null;
        items=Array.Empty<Episode>();
        save.IsEnabled=saving!=null;
        count.Text="";
        series.Text="작품 목록";
        cache.Clear();
        await Run(async ct=>{
            var root=AddressUri()??throw new InvalidDataException("HTTP 또는 HTTPS 주소를 입력하세요.");
            var title=Site.Name(root);
            var result=await Site.List(root,ct,name=>title=name);
            ct.ThrowIfCancellationRequested();
            items=result;
            series.Text=title;
            RememberTitle(root,title);
            count.Text=$"회차 {items.Length}개    ·    오래된 순";
            episodes.ItemsSource=items;
            save.IsEnabled=true;
            status.Text="왼쪽에서 읽을 회차를 선택하세요.";
            if(address.IsKeyboardFocusWithin)canvas.Focus();
        });
    }
    void Choose(object sender,SelectionChangedEventArgs e){
        if(Current is not {} episode)return;
        episodes.ScrollIntoView(episode);
        history.Clear();
        widePages.Clear();
        singlePages.Clear();
        cache.Clear();
        pages=Array.Empty<Page>();
        start=length=0;
        ShowPages();
    }
    static BitmapImage Decode(byte[] data){
        using var stream=new MemoryStream(data);
        var bitmap=new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption=BitmapCacheOption.OnLoad;
        bitmap.StreamSource=stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
    static bool Wide(BitmapImage image)=>image.PixelWidth>image.PixelHeight;
    async void ShowPages(){
        if(Current is not {} episode)return;
        length=0;
        await Run(async ct=>{
            if(pages.Length==0){
                var result=await Site.Pages(episode,ct);
                ct.ThrowIfCancellationRequested();
                pages=result;
            }
            async Task<BitmapImage> Load(int i){
                if(cache.TryGetValue(i,out var image))return image;
                var data=await Site.Read(pages[i],episode.Link,ct);
                image=await Task.Run(()=>Decode(data),ct);
                ct.ThrowIfCancellationRequested();
                return cache[i]=image;
            }
            foreach(var key in cache.Keys.Where(k=>Math.Abs(k-start)>2).ToArray()) cache.Remove(key);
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
        });
    }
    bool Single(int i)=>singlePages.Contains(i)||widePages.Contains(i);
    bool CanPair(int i)=>i+1<pages.Length&&!widePages.Contains(i)&&!widePages.Contains(i+1);
    int PageCount(int i)=>CanPair(i)&&!singlePages.Contains(i)?2:1;

    void TogglePages(object sender,RoutedEventArgs e){
        if(Current==null||busy||length==0||!CanPair(start))return;
        if(!singlePages.Add(start))singlePages.Remove(start);
        canvas.Focus();
        ShowPages();
    }
    void Fullscreen(object sender,RoutedEventArgs e){
        fullscreen=!fullscreen;
        if(fullscreen){
            previousSide=side.Visibility;
            previousState=WindowState;
            canvas.Focus();
            header.Visibility=footer.Visibility=side.Visibility=Visibility.Collapsed;
            WindowState=WindowState.Normal;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            WindowState=WindowState.Maximized;
        }else{
            WindowState=WindowState.Normal;
            ResizeMode=ResizeMode.CanResize;
            WindowStyle=WindowStyle.SingleBorderWindow;
            WindowState=previousState;
            header.Visibility=footer.Visibility=Visibility.Visible;
            side.Visibility=previousSide;
        }
        canvas.Focus();
        Dispatcher.InvokeAsync(()=>{
            if(IsActive && (fullscreen || !IsKeyboardFocusWithin))canvas.Focus();
        },System.Windows.Threading.DispatcherPriority.Input);
    }
    void ExitFullscreen(object sender,MouseButtonEventArgs e){
        if(fullscreen)Fullscreen(sender,e);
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
    void Retry(object sender,RoutedEventArgs e){
        if(Current==null)Open(sender,e);
        else{cache.Clear();ShowPages();}
    }
    void Toggle(object sender,RoutedEventArgs e)=>side.Visibility=side.IsVisible?Visibility.Collapsed:Visibility.Visible;
    void Flip(object sender,RoutedEventArgs e){
        rtl=!rtl;
        direction.Content=rtl?"우 → 좌":"좌 → 우";
        if(Current!=null&&!busy&&length>0)Draw();
    }
    void LeftClick(object sender,RoutedEventArgs e)=>MovePage(rtl);
    void RightClick(object sender,RoutedEventArgs e)=>MovePage(!rtl);
    void Wheel(object sender,MouseWheelEventArgs e)=>MovePage(e.Delta<0);
    void Turn(object sender,MouseButtonEventArgs e){
        canvas.Focus();
        MovePage((e.GetPosition(canvas).X<canvas.ActualWidth/2)==rtl);
    }
    void Keys(object sender,KeyEventArgs e){
        if(e.Key==Key.F11 || (fullscreen&&e.Key==Key.Escape)){
            if(!e.IsRepeat)Fullscreen(sender,e);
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
                if(!e.IsRepeat)TogglePages(sender,e);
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
    async void Download(object sender,RoutedEventArgs e){
        if(saving!=null){saving.Cancel();return;}
        using var dialog=new System.Windows.Forms.FolderBrowserDialog{Description="전체 회차 저장 위치"};
        if(dialog.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
        var all=items;
        var folder=Path.Combine(dialog.SelectedPath,Safe(series.Text));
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
            if(errors.Count>0)MessageBox.Show(string.Join("\n",errors.Take(10))+"\n같은 폴더에 다시 다운로드하면 이어받습니다.");
        }catch(OperationCanceledException){progress.Text="취소됨 · 같은 폴더에서 이어받기 가능";}
        catch(Exception ex){progress.Text=ex.Message;}
        finally{saving.Dispose();saving=null;save.Content="↓  전체 다운로드";save.IsEnabled=items.Length>0;}
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd,int message,IntPtr key,IntPtr flags);

    static int TestFocus(){
        var w=new Reader();
        var app=new Application();
        w.ContentRendered+=async (_,_)=>{
            try{
                var hwnd=new System.Windows.Interop.WindowInteropHelper(w).Handle;
                async Task Press(Key key){
                    var code=(IntPtr)KeyInterop.VirtualKeyFromKey(key);
                    PostMessage(hwnd,0x100,code,IntPtr.Zero);
                    PostMessage(hwnd,0x101,code,IntPtr.Zero);
                    await Task.Delay(250);
                }
                w.episodes.SelectionChanged-=w.Choose;
                w.episodes.Items.Add(new Episode("1화",new Uri(Site.Example)));
                w.episodes.SelectedIndex=0;
                w.pages=new Page[3];
                w.length=2;
                var pixel=Decode(Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///ywAAAAAAQABAAACAUwAOw=="));
                for(int i=0;i<3;i++)w.cache[i]=pixel;
                w.address.Focus();
                await Press(Key.F11);
                if(!w.fullscreen||!w.canvas.IsKeyboardFocused)throw new Exception("Fullscreen focus");
                await Press(Key.V);
                if(w.start!=0||w.length!=1)throw new Exception("Single page");
                await Press(Key.Left);
                if(w.start!=1||w.length!=2)throw new Exception("Shift pair");
                await Press(Key.Right);
                if(w.start!=0||w.length!=1)throw new Exception("Return to single");
                await Press(Key.V);
                if(w.start!=0||w.length!=2)throw new Exception("Restore pair");
                await Press(Key.Left);
                if(w.start!=2||w.length!=1)throw new Exception("Next page");
                await Press(Key.Right);
                if(w.start!=0||w.length!=2)throw new Exception("Previous page");
                await Press(Key.Escape);
                if(w.fullscreen||!w.canvas.IsKeyboardFocused)throw new Exception("Exit focus");
                w.fullscreenButton.Focus();
                w.fullscreenButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(250);
                if(!w.fullscreen||!w.canvas.IsKeyboardFocused)throw new Exception("Button focus");
                await Press(Key.Left);
                if(w.start!=2)throw new Exception("Button next page");
                await Press(Key.Escape);
                if(w.fullscreen)throw new Exception("Button exit");
                Console.WriteLine("F11, button, Left, Right, Escape passed");
                app.Shutdown(0);
            }catch(Exception ex){Console.Error.WriteLine(ex);app.Shutdown(1);}
        };
        return app.Run(w);
    }

    static int TestLayout(){
        Episode[] Rows(params (int id,string title)[] rows)=>Site.Parse(new Uri(Site.Example),
            string.Concat(rows.Select(row=>$"<button onclick=\"location.href='?wr_id={row.id}'\"><div class=\"episode-title\">{row.title}</div></button>"))).ToArray();
        var order=Site.ReadingOrder(new(){
            [2]=Rows((3,"단행본 번외편"),(2,"2화"),(1,"1화")),
            [1]=Rows((5,"2부 2화"),(4,"2부 1화"),(3,"단행본 번외편"))
        });
        if(!order.Select(ep=>ep.Title).SequenceEqual(new[]{"1화","2화","단행본 번외편","2부 1화","2부 2화"}))return 7;
        Console.WriteLine("Multi-page reverse order passed");
        var w=new Reader{pages=new Page[9]};
        w.widePages.Add(5);
        if(w.PageCount(0)!=2||w.PageCount(4)!=1||w.PageCount(5)!=1)return 1;
        w.singlePages.Add(0);
        if(w.PageCount(0)!=1||w.PageCount(1)!=2)return 2;
        w.singlePages.Add(6);
        if(w.PageCount(6)!=1||w.PageCount(7)!=2||w.PageCount(8)!=1)return 3;
        w.singlePages.Remove(6);
        if(w.PageCount(6)!=2||w.CanPair(5)||w.CanPair(4))return 4;
        foreach(var state in new[]{Visibility.Visible,Visibility.Collapsed}){
            w.side.Visibility=state;
            w.Fullscreen(w,new RoutedEventArgs());
            if(w.header.Visibility!=Visibility.Collapsed||w.footer.Visibility!=Visibility.Collapsed||
               w.side.Visibility!=Visibility.Collapsed||w.WindowStyle!=WindowStyle.None)return 5;
            w.Fullscreen(w,new RoutedEventArgs());
            if(w.side.Visibility!=state||w.WindowState!=WindowState.Normal||
               w.footer.Visibility!=Visibility.Visible||w.header.Visibility!=Visibility.Visible)return 6;
        }
        Console.WriteLine("Layout tests passed");
        return 0;
    }

    static int Test(){
        var url=new Uri(Site.Example);
        try{
            var list=Site.List(url,default).GetAwaiter().GetResult();
            var images=Site.Pages(list[0],default).GetAwaiter().GetResult();
            var window=new Reader();
            for(int i=0;i<2;i++)
                window.cache[i]=Decode(Site.Read(images[i],list[0].Link,default).GetAwaiter().GetResult());
            window.length=2;
            window.Draw();
            Console.WriteLine($"{list.Length} {list[0].Title} {images.Length} {window.cache[0].PixelWidth}");
            return list[0].Title.EndsWith("1화") && ((Image)window.spread.Children[1]).Source==window.cache[0]?0:1;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
