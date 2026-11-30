using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Microsoft.Win32;

namespace FormlineSetup;

record Package(string Id,string Name,string Description,string Kind,Version Version,string? Url=null,string? Hash=null,long Size=0);
static class Catalog {
    public const string Repo="vexascriptz/formline";
    public static readonly Version Current=new(1,1,0);
    public static readonly Package[] Builtins=[
      new("steam","Steam","Library and achievement toolkit","inno",new(0,9,0)),
      new("discord","Discord","Community creator toolkit","inno",new(1,8,0)),
      new("rich-presence","Rich Presence","Customize your Discord activity","nsis",new(0,1,0))
    ];
    public static readonly HttpClient Http=new(){Timeout=TimeSpan.FromMinutes(15)};
    static Catalog(){Http.DefaultRequestHeaders.UserAgent.ParseAdd("Formline-Setup/1.1");}
    public static Package? Parse(JsonElement r) {
      try {
        if(r.GetProperty("draft").GetBoolean()||r.GetProperty("prerelease").GetBoolean())return null;
        string tag=r.GetProperty("tag_name").GetString()??"";
        var m=Regex.Match(tag,@"^formline-([a-z][a-z0-9-]{0,48})-v([0-9]+\.[0-9]+\.[0-9]+)$");
        if(!m.Success||!Version.TryParse(m.Groups[2].Value,out var v))return null;
        string id=m.Groups[1].Value, filename=id=="hub"?"Formline-Setup.exe":$"Formline-{id}-Setup-{v}.exe";
        var builtin=Builtins.FirstOrDefault(p=>p.Id==id);
        string kind=id=="hub"?"self":builtin?.Kind??"", name=builtin?.Name??id, desc=builtin?.Description??"Formline application";
        if(id=="hub")name="Formline Setup";
        if(kind==""){
          string? line=(r.GetProperty("body").GetString()??"").Split('\n').FirstOrDefault(s=>s.StartsWith("FORMLINE-META: "));
          if(line==null)return null;
          using var meta=JsonDocument.Parse(line[15..]);var root=meta.RootElement;
          kind=root.GetProperty("kind").GetString()??"";
          name=root.GetProperty("name").GetString()??id;
          if(root.TryGetProperty("description",out var d))desc=d.GetString()??desc;
          if(kind!="inno"&&kind!="nsis")return null;
        }
        foreach(var a in r.GetProperty("assets").EnumerateArray()){
          if(a.GetProperty("name").GetString()!=filename)continue;
          string url=a.GetProperty("browser_download_url").GetString()??"";
          if(url!=$"https://github.com/{Repo}/releases/download/{tag}/{filename}")continue;
          string digest=a.GetProperty("digest").GetString()??"";
          long size=a.GetProperty("size").GetInt64();
          if(!Regex.IsMatch(digest,@"^sha256:[a-fA-F0-9]{64}$")||size<=0||size>1024L*1024*1024)continue;
          return new(id,name[..Math.Min(name.Length,65)],desc[..Math.Min(desc.Length,140)],kind,v,url,digest[7..],size);
        }
      } catch(Exception) {}
      return null;
    }
    public static async Task<List<Package>> Fetch(){
      var map=Builtins.ToDictionary(p=>p.Id);
      for(int page=1;page<=5;page++){
        using var doc=JsonDocument.Parse(await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases?per_page=100&page={page}"));
        foreach(var r in doc.RootElement.EnumerateArray()){
          var p=Parse(r);if(p!=null&&(!map.TryGetValue(p.Id,out var old)||p.Version>=old.Version))map[p.Id]=p;
        }
        if(doc.RootElement.GetArrayLength()<100)break;
      }
      return map.Values.ToList();
    }
    public static async Task<string> Download(Package p,Action<double> progress){
      if(p.Url==null||p.Hash==null)throw new InvalidOperationException("No verified package is published.");
      string path=Path.Combine(Path.GetTempPath(),"Formline-"+Guid.NewGuid().ToString("N")+".exe");
      try {
        using var response=await Http.GetAsync(p.Url,HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using var input=await response.Content.ReadAsStreamAsync();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total=0;byte[] buffer=new byte[65536];
        await using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
          int n;while((n=await input.ReadAsync(buffer))>0){
            total+=n;if(total>p.Size)throw new IOException("Package size mismatch.");
            hash.AppendData(buffer,0,n);await output.WriteAsync(buffer.AsMemory(0,n));progress((double)total/p.Size);
          }
        }
        if(total!=p.Size||!Convert.ToHexString(hash.GetHashAndReset()).Equals(p.Hash,StringComparison.OrdinalIgnoreCase))
          throw new IOException("Package verification failed.");
        return path;
      }catch{try{File.Delete(path);}catch{}throw;}
    }
    public static int Test(){
      const string h="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
      string json="""{"draft":false,"prerelease":false,"tag_name":"formline-steam-v0.9.0","assets":[{"name":"Formline-steam-Setup-0.9.0.exe","browser_download_url":"https://github.com/vexascriptz/formline/releases/download/formline-steam-v0.9.0/Formline-steam-Setup-0.9.0.exe","digest":"sha256:HASH","size":100}]}""".Replace("HASH",h);
      using var ok=JsonDocument.Parse(json);using var bad=JsonDocument.Parse(json.Replace("sha256:","bad:"));
      return Parse(ok.RootElement)?.Id=="steam"&&Parse(bad.RootElement)==null?0:1;
    }
}
static class Program {
  [STAThread] static int Main(string[] args){
    if(args.Contains("--self-test"))return Catalog.Test();
    var app=new Application();app.Run(new SetupWindow());return 0;
  }
}
class SetupWindow:Window {
  static readonly Brush Bg=B("#111112"), Rail=B("#181819"), Cream=B("#E8E1D4"), Ink=B("#151515"), Muted=B("#A2A09B"), Line=B("#30302E"), Card=B("#1B1B1C");
  static Brush B(string s)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
  readonly StackPanel sidebar=new(),content=new(),footer=new();
  readonly Grid body=new();readonly TextBlock status=new(),stepLabel=new();
  readonly List<Package> selected=new();List<Package> packages=Catalog.Builtins.ToList();
  Package? update;bool busy;int stage;readonly Button close,minimize;
  readonly string setupPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Formline","Setup","Formline-Setup.exe");
  public SetupWindow(){
    Title="Formline — Setup";Width=820;Height=540;WindowStartupLocation=WindowStartupLocation.CenterScreen;
    WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;FontFamily=new FontFamily("Segoe UI");
    var shell=new Border{Background=Bg,CornerRadius=new CornerRadius(19),BorderBrush=Line,BorderThickness=new Thickness(1),Margin=new Thickness(10),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=24,ShadowDepth=4,Opacity=.45}};
    Content=shell;var grid=new Grid();shell.Child=grid;grid.ColumnDefinitions.Add(new(){Width=new GridLength(218)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
    var left=new Border{Background=Rail,CornerRadius=new CornerRadius(18,0,0,18),Padding=new Thickness(27,31,23,24)};
    grid.Children.Add(left);var l=new Grid();left.Child=l;l.RowDefinitions.Add(new(){Height=GridLength.Auto});l.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});l.RowDefinitions.Add(new(){Height=GridLength.Auto});
    var logo=new StackPanel{Orientation=Orientation.Horizontal};var mark=new Grid{Width=31,Height=31,Margin=new Thickness(0,0,11,0)};
    for(int i=0;i<3;i++)mark.Children.Add(new Border{Width=27-i*7,Height=4,CornerRadius=new CornerRadius(2),Background=Cream,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(1,5+i*8,0,0)});
    logo.Children.Add(mark);logo.Children.Add(T("formline.",25,Cream,FontWeights.SemiBold));l.Children.Add(logo);
    sidebar.VerticalAlignment=VerticalAlignment.Center;Grid.SetRow(sidebar,1);l.Children.Add(sidebar);
    var version=T("WINDOWS   /   v1.1.0",10,Muted,FontWeights.SemiBold);Grid.SetRow(version,2);l.Children.Add(version);
    Grid.SetColumn(body,1);grid.Children.Add(body);body.RowDefinitions.Add(new(){Height=new GridLength(60)});body.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});body.RowDefinitions.Add(new(){Height=new GridLength(91)});
    var bar=new Grid{Background=Brushes.Transparent};bar.MouseLeftButtonDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Left&&e.OriginalSource is not System.Windows.Controls.Button)try{DragMove();}catch{}};
    var tag=T("INSTALLER",10,Muted,FontWeights.SemiBold);tag.VerticalAlignment=VerticalAlignment.Center;tag.Margin=new Thickness(35,0,0,0);bar.Children.Add(tag);
    var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,15,0)};
    minimize=MakeButton("−",false,()=>WindowState=WindowState.Minimized,36,32);close=MakeButton("×",false,()=>{if(!busy)Close();},36,32);controls.Children.Add(minimize);controls.Children.Add(close);bar.Children.Add(controls);body.Children.Add(bar);
    content.Margin=new Thickness(36,9,36,0);Grid.SetRow(content,1);body.Children.Add(content);
    footer.Margin=new Thickness(36,0,36,18);Grid.SetRow(footer,2);body.Children.Add(footer);
    Closing+=(s,e)=>{if(busy)e.Cancel=true;};
    Loaded+=async(s,e)=>await Refresh();Render();
  }
  static TextBlock T(string text,double size,Brush color,FontWeight? weight=null)=>new(){Text=text,FontSize=size,Foreground=color,FontWeight=weight??FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  Button MakeButton(string text,bool primary,Action action,double width=0,double height=44){
    var b=new Button{Content=text,Height=height,MinWidth=width,Padding=new Thickness(17,0,17,0),Foreground=primary?Ink:Cream,Background=primary?Cream:Card,BorderThickness=new Thickness(0),FontWeight=FontWeights.SemiBold,FontSize=13,Cursor=Cursors.Hand,Margin=new Thickness(0,0,8,0)};
    var template=new ControlTemplate(typeof(Button));var bd=new FrameworkElementFactory(typeof(Border));bd.SetValue(Border.CornerRadiusProperty,new CornerRadius(9));bd.SetBinding(Border.BackgroundProperty,new System.Windows.Data.Binding("Background"){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
    var cp=new FrameworkElementFactory(typeof(ContentPresenter));cp.SetValue(HorizontalAlignmentProperty,HorizontalAlignment.Center);cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);bd.AppendChild(cp);template.VisualTree=bd;b.Template=template;
    b.MouseEnter+=(s,e)=>{if(b.IsEnabled)b.Opacity=.82;};b.MouseLeave+=(s,e)=>b.Opacity=1;b.Click+=(s,e)=>action();return b;
  }
  void Header(string title,string sub){
    content.Children.Add(T($"0{stage+1}  /  "+new[]{"SELECT","INSTALL","FINISH"}[stage],10,Cream,FontWeights.SemiBold));
    var h=T(title,35,Cream,FontWeights.SemiBold);h.Margin=new Thickness(0,10,0,5);content.Children.Add(h);
    var d=T(sub,13,Muted);d.Margin=new Thickness(0,0,0,17);content.Children.Add(d);
  }
  void Render(){
    sidebar.Children.Clear();content.Children.Clear();footer.Children.Clear();
    foreach(var (label,index) in new[]{"Choose apps","Install","Finish"}.Select((v,i)=>(v,i))){
      var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,24)};
      var chip=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(8),Background=index==stage?Cream:Line,Margin=new Thickness(0,0,12,0)};
      chip.Child=T(index<stage?"✓":(index+1).ToString(),12,index==stage?Ink:Muted,FontWeights.SemiBold);((TextBlock)chip.Child).HorizontalAlignment=HorizontalAlignment.Center;
      row.Children.Add(chip);row.Children.Add(T(label,13,index==stage?Cream:Muted,index==stage?FontWeights.SemiBold:FontWeights.Normal));sidebar.Children.Add(row);
    }
    if(stage==0){
      Header("Choose your apps.","Select the Formline applications you want to install.");
      var list=new StackPanel();
      foreach(var p in packages.Where(p=>p.Id!="hub")){
        bool available=p.Url!=null;var border=new Border{Background=Card,BorderBrush=Line,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,7)};
        var row=new Grid();row.ColumnDefinitions.Add(new(){Width=new GridLength(30)});row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
        var cb=new CheckBox{VerticalAlignment=VerticalAlignment.Center,IsEnabled=available,IsChecked=selected.Any(x=>x.Id==p.Id),ToolTip=available?"Select for installation":"No verified release yet"};
        cb.Checked+=(s,e)=>{selected.RemoveAll(x=>x.Id==p.Id);selected.Add(p);UpdateButton();};cb.Unchecked+=(s,e)=>{selected.RemoveAll(x=>x.Id==p.Id);UpdateButton();};row.Children.Add(cb);
        var text=new StackPanel();text.Children.Add(T("Formline — "+p.Name,13,Cream,FontWeights.SemiBold));text.Children.Add(T(p.Description,11,Muted));Grid.SetColumn(text,1);row.Children.Add(text);
        var right=T(available?"v"+p.Version:"Not published",10,Muted);Grid.SetColumn(right,2);row.Children.Add(right);border.Child=row;list.Children.Add(border);
      }
      content.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=208});
      var buttons=new StackPanel{Orientation=Orientation.Horizontal};install=MakeButton("Install selected  →",true,()=>_ = Install(),158);buttons.Children.Add(install);buttons.Children.Add(MakeButton("Refresh",false,()=>_ = Refresh(),80));
      if(update!=null)buttons.Children.Add(MakeButton("Update setup",false,()=>_ = UpdateSetup(),100));footer.Children.Add(buttons);UpdateButton();
    }else if(stage==1){
      Header("Installing Formline.","Downloading and verifying each selected application.");
      content.Children.Add(progress);content.Children.Add(current);
    }else{
      Header(failed?"Installation incomplete.":"You're all set.",failed?"Review the result below and retry if needed.":"Your selected applications are ready.");
      content.Children.Add(T(resultText,13,Muted));var buttons=new StackPanel{Orientation=Orientation.Horizontal};
      buttons.Children.Add(MakeButton("Done",true,()=>Close(),105));buttons.Children.Add(MakeButton("Back",false,()=>{stage=0;Render();},85));footer.Children.Add(buttons);
    }
    if(status.Parent is Panel old)old.Children.Remove(status);status.Foreground=Muted;status.FontSize=11;status.Margin=new Thickness(0,10,0,0);status.TextWrapping=TextWrapping.Wrap;footer.Children.Add(status);
    var opacity=new DoubleAnimation(.5,1,TimeSpan.FromMilliseconds(160));content.BeginAnimation(OpacityProperty,opacity);
  }
  Button? install;readonly ProgressBar progress=new(){Height=8,Minimum=0,Maximum=1,Margin=new Thickness(0,24,0,12),Foreground=Cream,Background=Line};readonly TextBlock current=T("",13,Muted);
  string resultText="";bool failed;
  void UpdateButton(){if(install!=null){install.IsEnabled=!busy&&selected.Count>0;install.Opacity=install.IsEnabled?1:.45;install.Content=selected.Count==0?"Install selected  →":$"Install {selected.Count} app{(selected.Count==1?"":"s")}  →";}}
  async Task Refresh(){
    if(busy)return;busy=true;status.Text="Checking for releases…";UpdateButton();
    try{packages=await Catalog.Fetch();update=packages.FirstOrDefault(p=>p.Id=="hub"&&p.Version>Catalog.Current);selected.RemoveAll(x=>!packages.Any(p=>p.Id==x.Id&&p.Url!=null));for(int i=0;i<selected.Count;i++)selected[i]=packages.First(p=>p.Id==selected[i].Id);
      status.Text=packages.Any(p=>p.Id!="hub"&&p.Url!=null)?"Packages verified against release metadata.":"No app packages have been published yet.";
    }catch{status.Text="Couldn't reach the release feed. Try Refresh.";}
    finally{busy=false;Render();}
  }
  async Task Install(){
    if(busy||selected.Count==0)return;busy=true;stage=1;failed=false;resultText="";Render();
    try{
      var jobs=selected.ToArray();for(int i=0;i<jobs.Length;i++){
        var p=jobs[i];current.Text="Downloading "+p.Name+"…";int idx=i;string path=await Catalog.Download(p,f=>progress.Value=(idx+f*.8)/jobs.Length);
        try{current.Text="Installing "+p.Name+"…";var args=p.Kind=="inno"?"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /CLOSEAPPLICATIONS /NORESTARTAPPLICATIONS":"/S";
          using var process=Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false})??throw new IOException("Could not start package.");
          await process.WaitForExitAsync();if(process.ExitCode!=0)throw new IOException($"{p.Name} installer returned {process.ExitCode}.");
          resultText+=p.Name+" — installed\n";progress.Value=(double)(i+1)/jobs.Length;
        }finally{try{File.Delete(path);}catch{}}
      }
      try{var self=Environment.ProcessPath!;Directory.CreateDirectory(Path.GetDirectoryName(setupPath)!);if(!string.Equals(self,setupPath,StringComparison.OrdinalIgnoreCase))File.Copy(self,setupPath,true);}catch{resultText+="Setup could not be saved locally.\n";}
      status.Text="You can reopen Setup to check for new releases.";
    }catch(Exception ex){failed=true;resultText+=ex.Message;status.Text="Installation stopped; completed applications remain installed.";}
    finally{busy=false;stage=2;Render();}
  }
  async Task UpdateSetup(){
    if(busy||update==null)return;busy=true;status.Text="Downloading the new setup…";UpdateButton();
    try{string path=await Catalog.Download(update,f=>status.Text=$"Downloading setup… {f:P0}");
      Process.Start(new ProcessStartInfo(path){UseShellExecute=true});busy=false;Close();
    }catch(Exception ex){status.Text=ex.Message;busy=false;UpdateButton();}
  }
}
