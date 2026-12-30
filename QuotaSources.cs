using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

sealed partial class NaiwaIsland {
    // Read-only usage snapshots. Never open auth databases, invoke a CLI or make network requests.
    static class QuotaSources {
        static readonly DateTime epoch=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc);
        static object Get(object data,string key){
            var map=data as IDictionary<string,object>;object result;
            return map!=null&&map.TryGetValue(key,out result)?result:null;
        }
        static object[] ArrayOf(object data){return data as object[]??new object[0];}
        static double Number(object value){
            if(value==null||value is bool)return double.NaN;
            double n;return double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out n)?n:double.NaN;
        }
        static long Stamp(object raw){
            double n=Number(raw);
            if(n>0&&n<253402214400000d)return (long)(n>=1000000000000d?n/1000:n);
            DateTime stamp;
            if(raw is string&&DateTime.TryParse((string)raw,CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out stamp))return (long)(stamp-epoch).TotalSeconds;
            return 0;
        }
        static Budget Window(double used,int minutes,object reset,long stamp,long now){
            if(double.IsNaN(used)||used<0||used>100||minutes<=0||stamp<=0||stamp>now+60||now-stamp>Math.Min(86400,minutes*60))return null;
            long end=Stamp(reset);
            if(reset!=null&&(end<=now||end>now+60L*60*24*40))return null;
            if(reset==null&&now-stamp>3600)return null;
            return new Budget{used_percent=used,window_minutes=minutes,resets_at=end,observed=stamp};
        }
        static Quotas Pair(Budget first,Budget second){
            return first==null&&second==null?null:new Quotas{primary=first??second,secondary=first==null?null:second};
        }
        static Budget ClaudeWindow(object data,string key,int minutes,long at,long now){
            var v=Get(data,key);
            return Window(Number(Get(v,"used_percentage")??Get(v,"utilization")),minutes,Get(v,"resets_at"),at,now);
        }
        public static Quotas Parse(string provider,string json,long written,long now){
            var decoder=new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=32};
            var raw=decoder.DeserializeObject(json.TrimStart('\uFEFF',' ','\r','\n','\t'));
            var at=Get(raw,"at")==null?written:Stamp(Get(raw,"at"));
            if(provider=="Claude"){
                if(Get(raw,"samples")!=null){
                    if(Number(Get(raw,"version"))!=2)return null;
                    var sample=ArrayOf(Get(raw,"samples")).OrderByDescending(x=>Stamp(Get(x,"t"))).FirstOrDefault();
                    at=Stamp(Get(sample,"t"));
                    var stats=Get(sample,"u");
                    return Pair(Window(Number(Get(stats,"fh")),300,null,at,now),
                                Window(Number(Get(stats,"sd")),10080,null,at,now));
                }
                var data=Get(raw,"rate_limits")??raw;
                return Pair(ClaudeWindow(data,"five_hour",300,at,now),ClaudeWindow(data,"seven_day",10080,at,now));
            }
            if(provider=="Gemini"){
                var entry=ArrayOf(raw).FirstOrDefault(x=>Get(Get(x,"data"),"viewer")!=null)??raw;
                var viewer=Get(Get(entry,"data"),"viewer");
                var usage=Get(Get(viewer,"rpcs"),"getUsageInfo")??Get(entry,"getUsageInfo")??entry;
                var pools=ArrayOf(Get(usage,"pools"));
                var five=pools.FirstOrDefault(p=>Get(p,"poolType") as string=="GXU_FIVE_HOURLY");
                var week=pools.FirstOrDefault(p=>Get(p,"poolType") as string=="GXU_WEEKLY");
                return Pair(Window(Number(Get(five,"percentageUsed"))*100,300,Get(Get(five,"gxu"),"windowRefreshesAt"),at,now),
                    Window(Number(Get(week,"percentageUsed"))*100,10080,Get(Get(week,"gxu"),"windowRefreshesAt"),at,now));
            }
            if(provider=="Grok"){
                if(true.Equals(Get(raw,"usesPooledEnterpriseAllowance"))||false.Equals(Get(raw,"hasNonZeroIncludedLimit")))return null;
                var reset=Get(raw,"nextResetTimestampUtc");
                long period=Stamp(reset)-Stamp(Get(raw,"currentPeriodStart"));
                if(period<=0||period>2678400)period=604800;
                return Pair(Window(Number(Get(raw,"usagePercent")),(int)Math.Max(1,period/60),reset,at,now),null);
            }
            return null;
        }
        static void AddFiles(List<string> paths,string dir,string provider){
            if(string.IsNullOrWhiteSpace(dir))return;
            foreach(var name in new[]{"quota.json","usage.json","plan-usage.json"})paths.Add(Path.Combine(dir,name));
            if(provider=="Claude"){
                paths.Add(Path.Combine(dir,"plan-usage-history.json"));
                paths.Add(Path.Combine(dir,"daozai-usage.json"));
            }
        }
        static IEnumerable<string> Directories(string root){
            try{return Directory.Exists(root)?Directory.GetDirectories(root,"claude_*"):new string[0];}
            catch(IOException){return new string[0];}catch(UnauthorizedAccessException){return new string[0];}
        }
        public static Dictionary<string,Quotas> Scan(string home,string local,string roaming,string own){
            var available=new Dictionary<string,Quotas>();
            var now=(long)(DateTime.UtcNow-epoch).TotalSeconds;
            foreach(var name in new[]{"Claude","Gemini","Grok"}){
                var paths=new List<string>{Path.Combine(own,"Quota",name+".json")};
                AddFiles(paths,Path.Combine(home,"."+name.ToLowerInvariant()),name);
                AddFiles(paths,Path.Combine(local,name),name);
                AddFiles(paths,Path.Combine(roaming,name),name);
                if(name=="Claude"){
                    AddFiles(paths,Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR"),name);
                    foreach(var dir in Directories(Path.Combine(local,"Claude-Data")))AddFiles(paths,dir,name);
                    foreach(var dir in Directories(Path.Combine(local,"Packages")))AddFiles(paths,Path.Combine(dir,"LocalCache","Roaming","Claude"),name);
                }
                if(name=="Grok")AddFiles(paths,Path.Combine(roaming,"Grok Bot"),name);
                Quotas best=null;
                foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                    try{
                        var f=new FileInfo(path);
                        if(!f.Exists||f.Length<2||f.Length>2097152||(f.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                        var written=(long)(f.LastWriteTimeUtc-epoch).TotalSeconds;
                        if(written>now+60||now-written>86400)continue;
                        string text;
                        using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                        using(var reader=new StreamReader(stream,Encoding.UTF8))text=reader.ReadToEnd();
                        var q=Parse(name,text,written,now);
                        if(q!=null&&(best==null||q.primary.observed>best.primary.observed))best=q;
                    }catch(Exception){continue;}
                }
                if(best!=null)available[name]=best;
            }
            return available;
        }
    }
    Dictionary<string,Quotas> additional=new Dictionary<string,Quotas>();
    ComboBox service;
    bool scanning,updatingChoices;
    long nextCheck;
    async void DetectAdditional(){
        if(!aiRead||scanning||aiPanel==null||aiPanel.IsDisposed)return;
        scanning=true;
        try{
            var result=await Task.Run(()=>QuotaSources.Scan(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),dataRoot));
            if(!aiRead||IsDisposed)return;
            additional=result;
            ShowAiData();
        }catch(Exception){additional.Clear();if(!IsDisposed)ShowAiData();}
        finally{scanning=false;nextCheck=clock.ElapsedMilliseconds+60000;}
    }
    string ChooseService(){
        var choices=new[]{"Codex"}.Concat(new[]{"Claude","Gemini","Grok"}.Where(name=>aiRead&&additional.ContainsKey(name))).ToArray();
        var current=service.SelectedItem as string;
        if(!service.Items.Cast<string>().SequenceEqual(choices)){
            updatingChoices=true;
            try{
                service.Items.Clear();service.Items.AddRange(choices);
                service.SelectedIndex=Math.Max(0,Array.IndexOf(choices,current));
            }finally{updatingChoices=false;}
        }
        service.Visible=choices.Length>1;
        aiHeading.Visible=choices.Length==1;
        return (string)service.SelectedItem;
    }
}
