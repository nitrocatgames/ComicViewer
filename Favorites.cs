using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

using Avalonia.Interactivity;
namespace ComicViewer;

public partial class Reader
{
    readonly string favoritesPath;
    Dictionary<string,string> favorites=new();
    readonly Dictionary<string,string> titles=new();
    bool favoritesAvailable=true;

    Uri? AddressUri(){
        var value=(address.Text??"").Trim().Trim('"');
        if(Path.IsPathFullyQualified(value)){
            try{return LocalBooks.Location(value);}
            catch(ArgumentException){return null;}
        }
        value=value.Replace(@"\&","&");
        if(Uri.TryCreate(value,UriKind.Absolute,out var file)&&file.IsFile)return file;
        return Uri.TryCreate(value,UriKind.Absolute,out var uri) &&
            uri.Scheme is "http" or "https" && uri.Host.Length>0 ? uri:null;
    }

    void LoadFavorites(){
        try{
            if(File.Exists(favoritesPath))
                favorites=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(favoritesPath))
                    ??throw new JsonException();
        }catch(Exception ex){
            favoritesAvailable=false;
            status.Text=("즐겨찾기를 읽지 못했습니다. 기존 파일을 보호하기 위해 저장을 중지합니다.\n"+ex.Message);
        }
    }

    void SaveFavorites(Dictionary<string,string> updated){
        if(!favoritesAvailable)return;
        var temp=favoritesPath+"."+Guid.NewGuid()+".tmp";
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(favoritesPath)!);
            File.WriteAllText(temp,JsonSerializer.Serialize(updated));
            File.Move(temp,favoritesPath,true);
            favorites=updated;
            RefreshStar();
        }catch(Exception ex){
            status.Text=("즐겨찾기를 저장하지 못했습니다.\n"+ex.Message);
        }
    }

    void RememberTitle(Uri uri,string title){
        var key=uri.AbsoluteUri;
        titles[key]=title;
        if(favorites.TryGetValue(key,out var old)&&old!=title)
            SaveFavorites(new(favorites){[key]=title});
    }

    void RefreshStar(){
        var uri=AddressUri();
        var saved=uri!=null&&favorites.ContainsKey(uri.AbsoluteUri);
        star.IsEnabled=favoritesAvailable&&uri!=null;
        star.Content=saved?"★":"☆";
        star.Foreground=saved?Brushes.Gold:Brushes.LightGray;
        ToolTip.SetTip(star,saved?"즐겨찾기 삭제":"즐겨찾기 추가");
    }

    void ToggleFavorite(object sender,RoutedEventArgs e){
        if(AddressUri() is not {} uri)return;
        var updated=new Dictionary<string,string>(favorites);
        if(!updated.Remove(uri.AbsoluteUri))
            updated[uri.AbsoluteUri]=titles.GetValueOrDefault(uri.AbsoluteUri)??(uri.IsFile?LocalBooks.Title(uri):Site.Name(uri));
        SaveFavorites(updated);
    }

    ContextMenu FavoriteMenu(){
        var menu=new ContextMenu{Placement=PlacementMode.Bottom,
            MaxHeight=420,MinWidth=245,};
        if(favorites.Count==0)
            menu.Items.Add(new MenuItem{Header="주소창의 ☆로 작품을 추가하세요",IsEnabled=false,FlowDirection=FlowDirection.LeftToRight});
        foreach(var (url,name) in favorites.OrderBy(p=>p.Value,StringComparer.CurrentCultureIgnoreCase)){
            var label=new TextBlock{Text=name,TextWrapping=TextWrapping.Wrap,MaxWidth=325,Margin=new Thickness(4,6,8,6)};
            var item=new MenuItem{Header=label,FlowDirection=FlowDirection.LeftToRight};
            ToolTip.SetTip(item,url);
            item.Click+=(_,_)=>{
                Resume(url);
            };
            menu.Items.Add(item);
        }
        return menu;
    }
    void ShowFavorites(object sender,RoutedEventArgs e)=>FavoriteMenu().Open(favoritesButton);

    static int TestFavorites(){
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json");
        try{
            var w=new Reader(path);
            w.ToggleFavorite(w,new RoutedEventArgs());
            var other=new Reader(path);
            var first=(MenuItem)other.FavoriteMenu().Items[0]!;
            if(!((TextBlock)first.Header!).Text!.StartsWith("눈을 떠보니")||!Equals(other.star.Content,"★"))return 1;
            other.address.Text="https://example.org/comic";
            if(!Equals(other.star.Content,"☆"))return 2;
            other.ToggleFavorite(other,new RoutedEventArgs());
            var uri=other.AddressUri()!;
            other.RememberTitle(uri,Site.Name(uri,"<title>작품 &amp; 제목</title>"));
            if(other.favorites[uri.AbsoluteUri]!="작품 & 제목")return 3;
            other.ToggleFavorite(other,new RoutedEventArgs());
            other.address.Text=Site.Example;
            other.ToggleFavorite(other,new RoutedEventArgs());
            if(new Reader(path).favorites.Count!=0)return 4;
            Console.WriteLine("Favorites passed");
            return 0;
        }finally{File.Delete(path);}
    }
}
