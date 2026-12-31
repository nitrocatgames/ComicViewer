using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;
using System.Web;

record Episode(string Title,Uri Link);
record Page(Uri Source,Uri? Backup);

static class Site
{
    public const string Example="http://103.204.13.68:8904/bbs/board.php?bo_table=toons&stx=%EB%88%88%EC%9D%84+%EB%96%A0%EB%B3%B4%EB%8B%88+%EC%B5%9C%EA%B0%95+%EC%9E%A5%EB%B9%84%EC%99%80+%EC%9A%B0%EC%A3%BC%EC%84%A0%EC%9D%84+%EA%B0%80%EC%A7%80%EA%B3%A0+%EC%9E%88%EC%97%88%EA%B8%B0%EC%97%90%2C+%EB%8B%A8%EB%8F%85%EC%A3%BC%ED%83%9D%EC%9D%84+%EB%AA%A9%ED%91%9C%EB%A1%9C+%EC%9A%A9%EB%B3%91%EC%9C%BC%EB%A1%9C%EC%84%9C+%EC%9E%90%EC%9C%A0%EB%A1%AD%EA%B2%8C+%EC%82%B4%EA%B3%A0+%EC%8B%B6%EB%8B%A4&is=24005";
    static readonly HttpClient client=new(){Timeout=TimeSpan.FromSeconds(30),MaxResponseContentBufferSize=40000000};

    public static Uri Link(Uri root,string href){
        var url=new Uri(root,WebUtility.HtmlDecode(href.Trim()));
        if(url.Scheme is not ("http" or "https")) throw new InvalidDataException("HTTP 또는 HTTPS 주소를 입력하세요.");
        return url;
    }
    public static string Name(Uri url,string html=""){
        var query=HttpUtility.ParseQueryString(url.Query)["stx"]?.Trim();
        if(!string.IsNullOrEmpty(query))return query;
        var title=Regex.Match(html,@"(?is)<title\b[^>]*>(.*?)</title>").Groups[1].Value;
        title=Regex.Replace(WebUtility.HtmlDecode(title),@"\s+"," ").Trim();
        return title.Length>0?title:url.Host;
    }

    static async Task<HttpResponseMessage> Fetch(Uri url,Uri? from,CancellationToken ct){
        using var req=new HttpRequestMessage(HttpMethod.Get,url);
        req.Headers.Referrer=from;
        req.Headers.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ComicViewer/1.0");
        var response=await client.SendAsync(req,ct);
        try{return response.EnsureSuccessStatusCode();}
        catch{response.Dispose();throw;}
    }

    public static IEnumerable<Episode> Parse(Uri url,string html){
        var buttons=Regex.Matches(html,"""location\.href\s*=\s*'([^']*wr_id=\d+[^']*)'[^>]*>.*?class="episode-title[^"]*">([^<]+)""",RegexOptions.Singleline);
        var matches=buttons.Count>0?buttons:Regex.Matches(html,"""<a\b[^>]*?\shref=["']([^"']+)["'][^>]*>(.*?)</a>""",RegexOptions.Singleline|RegexOptions.IgnoreCase);
        foreach(Match match in matches){
            var title=WebUtility.HtmlDecode(Regex.Replace(match.Groups[2].Value,"<[^>]*>","")).Trim();
            if(title.Length==0)continue;
            if(buttons.Count==0 && !Regex.IsMatch(title,@"\d+\s*(화|회|편|권)|번외|외전|특별편|단행본|프롤로그|에필로그")
                && !Regex.IsMatch(match.Groups[1].Value,@"\bwr_id=\d+"))continue;
            if(!Uri.TryCreate(url,WebUtility.HtmlDecode(match.Groups[1].Value),out var target)||target.Scheme is not ("http" or "https")) continue;
            yield return new(title,target);
        }
    }

    // Pagination links can arrive out of order. Preserve each page's row order.
    internal static Episode[] ReadingOrder(SortedDictionary<int,Episode[]> pages)=>
        pages.Values.SelectMany(rows=>rows).DistinctBy(e=>e.Link).Reverse().ToArray();

    public static async Task<Episode[]> List(Uri root,CancellationToken ct,Action<string>? onTitle=null){
        var queue=new Queue<Uri>();
        var pages=new SortedDictionary<int,Episode[]>();
        queue.Enqueue(root);
        while(queue.TryDequeue(out var url)){
            if(!int.TryParse(HttpUtility.ParseQueryString(url.Query)["page"],out var page))page=1;
            if(pages.ContainsKey(page))continue;
            if(pages.Count>=200) throw new InvalidDataException("목록이 200페이지를 초과했습니다.");
            using var response=await Fetch(url,root,ct);
            var html=await response.Content.ReadAsStringAsync(ct);
            if(pages.Count==0)onTitle?.Invoke(Name(root,html));
            var current=response.RequestMessage!.RequestUri!;
            pages[page]=Parse(current,html).ToArray();
            foreach(Match m in Regex.Matches(html,"""<a href="([^"]*page=\d+[^"]*)" class="pg_page""")){
                var next=Link(current,m.Groups[1].Value);
                if(next.Authority==current.Authority) queue.Enqueue(next);
            }
        }
        var entries=ReadingOrder(pages);
        if(entries.Length==0) throw new InvalidDataException("회차를 찾지 못했습니다. 작품 목록 주소를 확인하세요.");
        return entries;
    }

    public static Page[] Images(Uri url,string html){
        string[] ArrayFor(string key){
            var m=Regex.Match(html,@"\b"+key+@"\s*=\s*(\[[^\]]*\])");
            return m.Success?JsonSerializer.Deserialize<string[]>(m.Groups[1].Value)!:Array.Empty<string>();
        }
        var images=ArrayFor("img_list");
        var backup=ArrayFor("img_list_2");
        if(images.Length==0){
            var area=Regex.Match(html,"""(?is)<(?:div|section)[^>]*(?:id|class)=["'](?:reader-area|comic-viewer|view-content|webtoon-viewer)["'][^>]*>(.*?)</(?:section|div)>""");
            images=Regex.Matches(area.Groups[1].Value,"""(?i)<img\b[^>]*?\s(?:data-src|src)=["']([^"']+)""").Select(m=>m.Groups[1].Value).ToArray();
        }
        if(images.Length==0) throw new InvalidDataException("본문 이미지를 찾지 못했습니다.");
        return images.Select((s,i)=>new Page(Link(url,s),i<backup.Length?Link(url,backup[i]):null)).ToArray();
    }

    public static async Task<Page[]> Pages(Episode ep,CancellationToken ct){
        using var response=await Fetch(ep.Link,null,ct);
        return Images(response.RequestMessage!.RequestUri!,await response.Content.ReadAsStringAsync(ct));
    }

    public static async Task<byte[]> Read(Page page,Uri from,CancellationToken ct){
        async Task<byte[]> Get(Uri uri){
            using var r=await Fetch(uri,from,ct);
            var data=await r.Content.ReadAsByteArrayAsync(ct);
            if(data.Length<12 || data[0] is not (255 or 137 or 71 or 82)) throw new InvalidDataException("이미지 응답 오류");
            return data;
        }
        try{return await Get(page.Source);}
        catch when(page.Backup!=null && !ct.IsCancellationRequested){return await Get(page.Backup);}
    }
}
