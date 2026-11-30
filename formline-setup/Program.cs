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

record Package(string Id,string Name,string Description,string Kind,Version Version,string? Url=null,string? Hash=null,long Size=0,bool Preview=false);
static class Catalog {
    public const string Repo="vexascriptz/formline";
    public static readonly Version Current=new(1,2,0);
    public static readonly Package[] Builtins=[
      new("steam","Steam","Library and achievement toolkit","inno",new(0,9,0)),
      new("discord","Discord","Community creator toolkit","inno",new(1,8,0)),
      new("rich-presence","Rich Presence","Customize your Discord activity","nsis",new(0,1,0))
    ];
    public static readonly HttpClient Http=new(){Timeout=TimeSpan.FromMinutes(15)};
    static Catalog(){Http.DefaultRequestHeaders.UserAgent.ParseAdd("Formline-Setup/1.2");}
    public static Package? Parse(JsonElement r) {
      try {
        if(r.GetProperty("draft").GetBoolean())return null;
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
          using var meta=JsonDocument.Parse(line["FORMLINE-META: ".Length..]);var root=meta.RootElement;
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
          return new(id,name[..Math.Min(name.Length,65)],desc[..Math.Min(desc.Length,140)],kind,v,url,digest[7..],size,r.GetProperty("prerelease").GetBoolean());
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
      using var pre=JsonDocument.Parse(json.Replace("\"prerelease\":false","\"prerelease\":true"));
      using var badHost=JsonDocument.Parse(json.Replace("https://github.com/","https://example.com/"));
      return Parse(ok.RootElement)?.Id=="steam"&&Parse(bad.RootElement)==null&&Parse(pre.RootElement)?.Preview==true&&Parse(badHost.RootElement)==null?0:1;
    }
}
static class SetupStorage {
  public static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Formline","Setup");
  public static readonly string Target=Path.Combine(Root,"Formline-Setup.exe");
  static readonly string Receipts=Path.Combine(Root,"installed.json");
  public static Dictionary<string,string> Versions(){
    try{return JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Receipts))??new();}catch{return new();}
  }
  public static void Record(Package p){
    Directory.CreateDirectory(Root);var map=Versions();map[p.Id]=p.Version.ToString();
    File.WriteAllText(Receipts+".tmp",JsonSerializer.Serialize(map));File.Move(Receipts+".tmp",Receipts,true);
  }
  public static void SaveSelf(){
    Directory.CreateDirectory(Root);var self=Environment.ProcessPath??throw new IOException("Setup path unavailable.");
    if(!string.Equals(self,Target,StringComparison.OrdinalIgnoreCase)){
      File.Copy(self,Target+".new",true);File.Move(Target+".new",Target,true);
    }
    try{
      var start=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"Formline");Directory.CreateDirectory(start);
      var type=Type.GetTypeFromProgID("WScript.Shell");
      if(type!=null){dynamic shell=Activator.CreateInstance(type)!;dynamic link=shell.CreateShortcut(Path.Combine(start,"Formline Setup.lnk"));link.TargetPath=Target;link.WorkingDirectory=Root;link.Save();}
    }catch{}
  }
  public static string Installed(Package p){
    string? key=p.Id=="steam"?"Formline.Steam.Desktop_is1":p.Id=="discord"?"Formline.Discord.Desktop_is1":null;
    if(key!=null){
      try{using var k=Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\"+key);if(k?.GetValue("DisplayVersion") is string v)return v;}catch{}
    }
    return Versions().TryGetValue(p.Id,out var stored)?stored:"";
  }
}
static class Program {
  [STAThread] static int Main(string[] args){
    if(args.Contains("--self-test"))return Catalog.Test();
    if(args.Length==2&&args[0]=="--replace"&&int.TryParse(args[1],out var parent)){
      try{try{using var old=Process.GetProcessById(parent);if(!old.WaitForExit(30000))return 2;}catch(ArgumentException){}
        SetupStorage.SaveSelf();
        Process.Start(new ProcessStartInfo(SetupStorage.Target){UseShellExecute=true});return 0;
      }catch(Exception ex){MessageBox.Show("Setup update failed: "+ex.Message,"Formline");return 2;}
    }
    var app=new Application();
    if(args.Contains("--ui-test"))return new SetupWindow().TestUi();
    app.Run(new SetupWindow());return 0;
  }
}
class SetupWindow:Window {
  static readonly Brush Bg=B("#111113"), Rail=B("#19191B"), Cream=B("#F2F0ED"), Ink=B("#19191B"), Muted=B("#A29FA0"), Line=B("#333336"), Card=B("#1D1D20"), Selected=B("#27272A"), Quiet=B("#777579");
  static Brush B(string s)=>new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
  readonly StackPanel sidebar=new(),content=new(),footer=new();
  readonly Grid body=new();readonly TextBlock status=new();readonly List<Button> rows=new();
  readonly List<Package> selected=new();List<Package> packages=Catalog.Builtins.ToList();
  Package? update;bool busy;int stage;readonly Button close,minimize;
  
  public SetupWindow(){
    Title="Formline — Setup";Width=820;Height=520;WindowStartupLocation=WindowStartupLocation.CenterScreen;
    WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;ResizeMode=ResizeMode.NoResize;FontFamily=new FontFamily("Segoe UI");SnapsToDevicePixels=true;UseLayoutRounding=true;
    var shell=new Border{Background=Bg,CornerRadius=new CornerRadius(19),BorderBrush=Line,BorderThickness=new Thickness(1),Margin=new Thickness(12),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=26,ShadowDepth=6,Opacity=.45}};
    Content=shell;var grid=new Grid();shell.Child=grid;grid.ColumnDefinitions.Add(new(){Width=new GridLength(216)});grid.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});
    var left=new Border{Background=Rail,CornerRadius=new CornerRadius(18,0,0,18),Padding=new Thickness(27,32,24,26)};
    grid.Children.Add(left);var l=new Grid();left.Child=l;l.RowDefinitions.Add(new(){Height=GridLength.Auto});l.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});l.RowDefinitions.Add(new(){Height=GridLength.Auto});
    var logo=new StackPanel{Orientation=Orientation.Horizontal};
    var art=new Canvas{Width=40,Height=40};
    art.Children.Add(new Border{Width=40,Height=40,Background=B("#232326"),CornerRadius=new CornerRadius(10)});
    art.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse("M11 29V11H29M11 20H24M22 29H29V22"),Stroke=B("#F2F0ED"),StrokeThickness=3.3,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round});
    logo.Children.Add(new Viewbox{Width=36,Height=36,Margin=new Thickness(0,0,10,0),Child=art});
    logo.Children.Add(T("formline",25,Cream,FontWeights.SemiBold));l.Children.Add(logo);
    sidebar.VerticalAlignment=VerticalAlignment.Center;Grid.SetRow(sidebar,1);l.Children.Add(sidebar);
    var version=new Border{Background=B("#252527"),CornerRadius=new CornerRadius(7),Padding=new Thickness(10,7,10,7),HorizontalAlignment=HorizontalAlignment.Left};
    version.Child=T("WINDOWS  ·  v1.2.0",10,Muted,FontWeights.SemiBold);Grid.SetRow(version,2);l.Children.Add(version);
    Grid.SetColumn(body,1);grid.Children.Add(body);body.RowDefinitions.Add(new(){Height=new GridLength(64)});body.RowDefinitions.Add(new(){Height=new GridLength(1,GridUnitType.Star)});body.RowDefinitions.Add(new(){Height=new GridLength(86)});
    var bar=new Grid{Background=Brushes.Transparent};bar.MouseLeftButtonDown+=(s,e)=>{if(e.ChangedButton==MouseButton.Left&&!IsInsideButton(e.OriginalSource as DependencyObject))try{DragMove();}catch{}};
    var tag=T("INSTALLER",10,Muted,FontWeights.SemiBold);tag.VerticalAlignment=VerticalAlignment.Center;tag.Margin=new Thickness(35,0,0,0);bar.Children.Add(tag);
    var controls=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,15,0)};
    minimize=MakeButton("−",false,()=>WindowState=WindowState.Minimized,36,32);close=MakeButton("×",false,()=>{if(!busy)Close();},36,32);controls.Children.Add(minimize);controls.Children.Add(close);bar.Children.Add(controls);body.Children.Add(bar);
    content.Margin=new Thickness(40,6,44,0);Grid.SetRow(content,1);body.Children.Add(content);
    footer.Margin=new Thickness(40,0,44,18);Grid.SetRow(footer,2);body.Children.Add(footer);
    Closing+=(s,e)=>{if(busy)e.Cancel=true;};
    Loaded+=async(s,e)=>await Refresh();Render();
  }
  static TextBlock T(string text,double size,Brush color,FontWeight? weight=null)=>new(){Text=text,FontSize=size,Foreground=color,FontWeight=weight??FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
  static bool IsInsideButton(DependencyObject? node){
    while(node!=null){if(node is System.Windows.Controls.Button)return true;
      node=node is Visual?VisualTreeHelper.GetParent(node):LogicalTreeHelper.GetParent(node);}
    return false;
  }
  static ControlTemplate Template(bool stretch=false){
    var template=new ControlTemplate(typeof(Button));
    var border=new FrameworkElementFactory(typeof(Border));
    border.SetValue(Border.CornerRadiusProperty,new CornerRadius(10));
    foreach(var pair in new[]{(Border.BackgroundProperty,"Background"),(Border.BorderBrushProperty,"BorderBrush"),(Border.BorderThicknessProperty,"BorderThickness"),(Border.PaddingProperty,"Padding")})
      border.SetBinding(pair.Item1,new System.Windows.Data.Binding(pair.Item2){RelativeSource=new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)});
    var cp=new FrameworkElementFactory(typeof(ContentPresenter));
    cp.SetValue(HorizontalAlignmentProperty,stretch?HorizontalAlignment.Stretch:HorizontalAlignment.Center);
    cp.SetValue(VerticalAlignmentProperty,VerticalAlignment.Center);border.AppendChild(cp);template.VisualTree=border;return template;
  }
  Button MakeButton(string text,bool primary,Action action,double width=0,double height=44){
    bool caption=height==32;
    var b=new Button{Content=text,Height=height,MinWidth=width,Padding=new Thickness(caption?0:16,0,caption?0:16,0),Foreground=primary?Ink:caption?Muted:Cream,Background=primary?Cream:caption?Brushes.Transparent:Card,BorderThickness=new Thickness(0),FontWeight=FontWeights.SemiBold,FontSize=caption?17:13,Cursor=Cursors.Hand,Margin=new Thickness(0,0,8,0),Template=Template()};
    b.MouseEnter+=(s,e)=>{if(b.IsEnabled){if(caption)b.Background=B("#29292C");else b.Opacity=.84;}};
    b.MouseLeave+=(s,e)=>{if(caption)b.Background=Brushes.Transparent;b.Opacity=b.IsEnabled?1:.45;};
    b.Click+=(s,e)=>action();return b;
  }
  Button AppRow(Package p){
    bool available=p.Url!=null;string installed=SetupStorage.Installed(p);
    var row=new Grid();row.ColumnDefinitions.Add(new(){Width=new GridLength(32)});row.ColumnDefinitions.Add(new(){Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new(){Width=GridLength.Auto});
    var check=new Border{Width=19,Height=19,CornerRadius=new CornerRadius(5),BorderThickness=new Thickness(1),VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Left};
    var tick=T("✓",13,Ink,FontWeights.Bold);tick.HorizontalAlignment=HorizontalAlignment.Center;check.Child=tick;row.Children.Add(check);
    var label=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
    label.Children.Add(T("Formline — "+p.Name,13,Cream,FontWeights.SemiBold));
    var description=T(p.Description,11,Muted);description.Margin=new Thickness(0,3,0,0);label.Children.Add(description);
    Grid.SetColumn(label,1);row.Children.Add(label);
    var version=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(8,0,0,0)};
    var versionText=T(available?"v"+p.Version:"Not available",10,available?Muted:Quiet);versionText.HorizontalAlignment=HorizontalAlignment.Right;version.Children.Add(versionText);
    string note=installed!=""?(Version.TryParse(installed,out var old)&&p.Version>old?"Update available":"Installed"):p.Preview?"Preview":"";
    if(note!=""){var n=T(note,10,Muted);n.HorizontalAlignment=HorizontalAlignment.Right;n.Margin=new Thickness(0,3,0,0);version.Children.Add(n);}
    Grid.SetColumn(version,2);row.Children.Add(version);
    var button=new Button{Content=row,Height=59,Padding=new Thickness(14,0,14,0),Margin=new Thickness(0,0,0,7),BorderThickness=new Thickness(1),Cursor=Cursors.Hand,Template=Template(true),HorizontalContentAlignment=HorizontalAlignment.Stretch};
    System.Windows.Automation.AutomationProperties.SetName(button,"Formline "+p.Name);
    void Paint(bool hover=false){
      bool chosen=selected.Any(x=>x.Id==p.Id);
      button.Background=chosen?Selected:hover?B("#252528"):Card;button.BorderBrush=chosen?B("#77736D"):Line;
      check.Background=chosen?Cream:Brushes.Transparent;check.BorderBrush=chosen?Cream:B("#626265");
      tick.Visibility=chosen?Visibility.Visible:Visibility.Hidden;
    }
    button.MouseEnter+=(s,e)=>Paint(true);button.MouseLeave+=(s,e)=>Paint();
    button.Click+=(s,e)=>{
      if(busy)return;
      if(!available){status.Text="The "+p.Name+" package is not published yet. Refresh to check again.";return;}
      if(selected.Any(x=>x.Id==p.Id))selected.RemoveAll(x=>x.Id==p.Id);else selected.Add(p);
      Paint(button.IsMouseOver);UpdateButton();
    };
    Paint();return button;
  }
  void Header(string title,string sub){
    content.Children.Add(T($"0{stage+1}  /  "+new[]{"SELECT","INSTALL","FINISH"}[stage],10,Cream,FontWeights.SemiBold));
    var h=T(title,36,Cream,FontWeights.SemiBold);h.Margin=new Thickness(0,10,0,5);content.Children.Add(h);
    var d=T(sub,13,Muted);d.Margin=new Thickness(0,0,0,20);content.Children.Add(d);
  }
  void Render(){
    sidebar.Children.Clear();content.Children.Clear();footer.Children.Clear();rows.Clear();
    var railLabel=T("SETUP",10,Quiet,FontWeights.Bold);railLabel.Margin=new Thickness(7,0,0,23);sidebar.Children.Add(railLabel);
    foreach(var (label,index) in new[]{"Choose apps","Install","Finish"}.Select((v,i)=>(v,i))){
      var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,24)};
      var chip=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(8),Background=index==stage?Cream:Line,Margin=new Thickness(0,0,12,0)};
      chip.Child=T(index<stage?"✓":(index+1).ToString(),12,index==stage?Ink:Muted,FontWeights.SemiBold);((TextBlock)chip.Child).HorizontalAlignment=HorizontalAlignment.Center;
      row.Children.Add(chip);row.Children.Add(T(label,13,index==stage?Cream:Muted,index==stage?FontWeights.SemiBold:FontWeights.Normal));sidebar.Children.Add(row);
    }
    if(stage==0){
      Header("Install Formline.","Choose the apps you want on this device.");
      var list=new StackPanel();
      foreach(var p in packages.Where(p=>p.Id!="hub")){var item=AppRow(p);rows.Add(item);list.Children.Add(item);}
      content.Children.Add(new ScrollViewer{Content=list,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=205});
      var buttons=new StackPanel{Orientation=Orientation.Horizontal};install=MakeButton("Install selected  →",true,()=>_ = Install(),158);buttons.Children.Add(install);buttons.Children.Add(MakeButton("Refresh",false,()=>_ = Refresh(),82));
      if(update!=null)buttons.Children.Add(MakeButton("Update setup",false,()=>_ = UpdateSetup(),110));footer.Children.Add(buttons);UpdateButton();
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
      status.Text=packages.Any(p=>p.Id!="hub"&&p.Url!=null)?"Installs to your user account. No administrator access needed for the bundled apps.":"App packages are being prepared. Refresh to check for published releases.";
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
          SetupStorage.Record(p);resultText+=p.Name+" — installed\n";progress.Value=(double)(i+1)/jobs.Length;
        }finally{try{File.Delete(path);}catch{}}
      }
      try{SetupStorage.SaveSelf();}catch{resultText+="Setup could not be saved locally.\n";}
      status.Text="You can reopen Setup to check for new releases.";
    }catch(Exception ex){failed=true;resultText+=ex.Message;status.Text="Installation stopped; completed applications remain installed.";}
    finally{busy=false;stage=2;Render();}
  }
  public int TestUi(){
    packages=[new("test","Test app","Local UI fixture","inno",new(1,0,0),"https://example.test/file.exe","hash",1)];
    stage=0;busy=false;Render();
    if(rows.Count!=1||install==null||install.IsEnabled)return 1;
    rows[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(selected.Count!=1||!install.IsEnabled)return 2;
    rows[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    if(selected.Count!=0||install.IsEnabled)return 3;
    stage=1;Render();stage=2;Render();stage=0;Render();return 0;
  }
  async Task UpdateSetup(){
    if(busy||update==null)return;busy=true;status.Text="Downloading the new setup…";UpdateButton();
    try{string path=await Catalog.Download(update,f=>status.Text=$"Downloading setup… {f:P0}");
      Process.Start(new ProcessStartInfo(path,$"--replace {Environment.ProcessId}"){UseShellExecute=false});busy=false;Close();
    }catch(Exception ex){status.Text=ex.Message;busy=false;UpdateButton();}
  }
}
