using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Globalization;

sealed partial class NaiwaIsland {
    public sealed class Budget {
        public long observed {get;set;}
        public double used_percent {get;set;}
        public int window_minutes {get;set;}
        public long resets_at {get;set;}
        public string Format(DateTime now){
            if(resets_at==0&&observed>0)return "剩余 "+(100-used_percent).ToString("0.#")+"% · 未提供重置时间";
            if(resets_at<=0||resets_at>253402214400L||window_minutes<=0)return "未提供完整额度信息";
            var reset=new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(resets_at).ToLocalTime();
            string window=window_minutes%1440==0?window_minutes/1440+" 天":window_minutes%60==0?window_minutes/60+" 小时":window_minutes+" 分钟";
            return window+"  ·  "+(reset<=now?"已过重置时间，等待更新":
                "剩余 "+Math.Max(0,Math.Min(100,100-used_percent)).ToString("0.#")+"%    "+reset.ToString("MM-dd HH:mm")+" 重置");
        }
    }
    public sealed class Quotas{public string limit_id {get;set;} public Budget primary {get;set;} public Budget secondary {get;set;}}
    public sealed class UsageBody{public Quotas rate_limits {get;set;}}
    public sealed class UsageEvent{public UsageBody payload {get;set;}}
    sealed class SessionStatus {
        public string state;
        public DateTime last,quotaAt,completed;
        public Quotas limits;
        public long size;
        public void ReadEvent(string line){
            if(!line.StartsWith("{\"timestamp\":\"",StringComparison.Ordinal)||line.Length<40)return;
            int k=line.IndexOf('"',14);
            if(k<=14||k>60)return;
            DateTime stamp;
            if(!DateTime.TryParse(line.Substring(14,k-14),CultureInfo.InvariantCulture,DateTimeStyles.AdjustToUniversal|DateTimeStyles.AssumeUniversal,out stamp))return;
            stamp=stamp.ToLocalTime();
            const string marker="\"type\":\"event_msg\",\"payload\":{\"type\":\"";
            int i=line.IndexOf(marker,0,Math.Min(180,line.Length),StringComparison.Ordinal);
            if(i<0)return;
            i+=marker.Length;
            int end=line.IndexOf('"',i);if(end<i||end-i>32)return;
            var kind=line.Substring(i,end-i);
            if(stamp>=last){
                if(kind=="task_started"||kind=="turn_started")state="运行中";
                else if(kind=="task_complete"||kind=="turn_complete"){state="已完成";completed=stamp;}
                else if(kind=="turn_aborted")state="已中止";
                else if(kind=="error")state="发生错误";
                else if(state==null&&(kind=="agent_reasoning"||kind=="exec_command_begin"||kind=="agent_message"))state="有活动";
                last=stamp;
            }
            if(kind!="token_count"||line.Length>40000||stamp<quotaAt)return;
            try{
                var record=new JavaScriptSerializer().Deserialize<UsageEvent>(line);
                var q=record.payload.rate_limits;
                if(q!=null && (q.limit_id==null||q.limit_id=="codex") && (q.primary!=null||q.secondary!=null)){
                    limits=q;quotaAt=stamp;
                }
            }catch(ArgumentException){}catch(InvalidOperationException){}
        }
        public SessionStatus ReadTail(string path){
            var copy=(SessionStatus)MemberwiseClone();
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
                long length=file.Length;
                if(length==size)return this;
                if(length<size)copy=new SessionStatus();
                long start=Math.Max(0,Math.Max(copy.size-512,length-1024*1024));
                file.Position=start;
                using(var reader=new StreamReader(file,Encoding.UTF8)){
                    if(start>0)reader.ReadLine();
                    string line;while((line=reader.ReadLine())!=null)copy.ReadEvent(line);
                }
                copy.size=length;
            }
            return copy;
        }
    }
    static readonly string sessionsDir=Path.Combine(Environment.GetEnvironmentVariable("CODEX_HOME")??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex"),"sessions");
    static readonly string aiPrefs=Path.Combine(dataRoot,"ai.txt");
    readonly Dictionary<string,SessionStatus> aiRecords=new Dictionary<string,SessionStatus>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> touched=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    FileSystemWatcher aiWatcher;
    bool aiAlert,aiBusy,aiRead=true,initialAi=true;
    long nextAi,scanAt;
    IslandPage aiPanel;
    Label aiHeading;
    BudgetStrip firstMeter,secondMeter;
    void StartAi(){
        try{if(File.Exists(aiPrefs)){var v=File.ReadAllText(aiPrefs);aiRead=v!="off";aiAlert=v=="alerts";}}catch(IOException){}
        if(aiRead)WatchLogs();
    }
    void WatchLogs(){
        if(!Directory.Exists(sessionsDir)||aiWatcher!=null)return;
        try{
            aiWatcher=new FileSystemWatcher(sessionsDir,"rollout-*.jsonl"){IncludeSubdirectories=true,NotifyFilter=NotifyFilters.Size|NotifyFilters.LastWrite|NotifyFilters.FileName};
            FileSystemEventHandler change=delegate(object s,FileSystemEventArgs e){lock(touched){if(touched.Count<128)touched.Add(e.FullPath);}};
            aiWatcher.Changed+=change;aiWatcher.Created+=change;aiWatcher.EnableRaisingEvents=true;
        }catch(Exception){if(aiWatcher!=null)aiWatcher.Dispose();aiWatcher=null;}
    }
    void TickAi(){
        if(clock.ElapsedMilliseconds>=nextCheck&&aiPanel!=null&&!aiPanel.IsDisposed)DetectAdditional();
        if(!aiRead||aiBusy||clock.ElapsedMilliseconds<nextAi)return;
        nextAi=clock.ElapsedMilliseconds+4000;
        var paths=new List<string>();
        lock(touched){paths.AddRange(touched);touched.Clear();}
        bool scan=clock.ElapsedMilliseconds>=scanAt;
        if(scan){scanAt=clock.ElapsedMilliseconds+(aiWatcher==null?30000:300000);WatchLogs();}
        if(scan||paths.Count>0)PollAi(paths,scan);
    }
    async void PollAi(List<string> paths,bool scan){
        aiBusy=true;
        try{
            var previous=new Dictionary<string,SessionStatus>(aiRecords,StringComparer.OrdinalIgnoreCase);
            var fresh=await Task.Run(delegate{
                var found=new Dictionary<string,SessionStatus>(StringComparer.OrdinalIgnoreCase);
                if(scan&&Directory.Exists(sessionsDir)){
                    paths.AddRange(new DirectoryInfo(sessionsDir).EnumerateFiles("rollout-*.jsonl",SearchOption.AllDirectories)
                        .OrderByDescending(p=>p.LastWriteTimeUtc).Take(8).Select(p=>p.FullName));
                }
                foreach(var path in paths.Distinct(StringComparer.OrdinalIgnoreCase)){
                    SessionStatus before;
                    if(!previous.TryGetValue(path,out before))before=new SessionStatus();
                    try{found[path]=before.ReadTail(path);}catch(IOException){}catch(UnauthorizedAccessException){}
                }
                return found;
            });
            if(IsDisposed||!aiRead)return;
            foreach(var pair in fresh){
                SessionStatus prior;
                aiRecords.TryGetValue(pair.Key,out prior);
                var v=pair.Value;
                if(aiAlert&&!initialAi&&v.state=="已完成"&&(prior==null||prior.completed<v.completed)
                    && (DateTime.Now-v.completed).Duration()<TimeSpan.FromMinutes(2))
                    PushCard("Codex  ·  任务已完成","点击查看剩余额度",OpenAi);
                aiRecords[pair.Key]=v;
            }
            foreach(var key in aiRecords.OrderByDescending(x=>x.Value.last).Skip(24).Select(x=>x.Key).ToArray())aiRecords.Remove(key);
            initialAi=false;ShowAiData();
        }catch(Exception ex){System.Diagnostics.Debug.WriteLine(ex.Message);if(aiPanel!=null&&!aiPanel.IsDisposed)aiHeading.Text="日志暂不可用，请稍后刷新";}
        finally{aiBusy=false;}
    }
    void OpenAi(){
        if(aiPanel!=null&&!aiPanel.IsDisposed){aiPanel.Activate();return;}
        var f=aiPanel=NewPage("AI 额度",245,ToolIcon.Activity);
        aiHeading=Caption(f,"Codex",18,10,295,34,true);
        service=Add(f,new LanguageChoice{ItemHeight=Px(24),DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="额度来源",BackColor=secondary,ForeColor=foreground},17,12,211,31);
        service.SelectedIndexChanged+=delegate{if(!updatingChoices&&!f.IsDisposed&&f==aiPanel)ShowAiData();};
        ActionButton(f,"刷新",317,10,85,delegate{nextAi=scanAt=nextCheck=0;TickAi();});
        firstMeter=Add(f,new BudgetStrip{Hue=Ink.Gold},16,55,388,80);
        secondMeter=Add(f,new BudgetStrip{Hue=Ink.Leaf},16,145,388,80);
        additional.Clear();Present(f);ShowAiData();nextAi=scanAt=nextCheck=0;TickAi();
    }
    void ShowAiData(){
        if(aiPanel==null||aiPanel.IsDisposed)return;
        var newest=aiRecords.Values.Where(x=>x.limits!=null).OrderByDescending(x=>x.quotaAt).FirstOrDefault();
        aiHeading.Text=!aiRead?"Codex  ·  已在设置中关闭":newest==null?"尚无额度记录，使用 Codex 后刷新":"Codex  ·  剩余额度";
        string selected=ChooseService();
        var limits=selected=="Codex"?(newest==null?null:newest.limits):additional[selected];
        firstMeter.Value=limits==null?null:limits.primary;
        secondMeter.Value=limits==null?null:limits.secondary;
        aiPanel.BodyHeight=limits==null?64:limits.secondary==null?155:245;
        foreach(var meter in new[]{firstMeter,secondMeter}){
            meter.AccessibleName=meter.Value==null?"暂无额度":meter.Value.Format(DateTime.Now);
            meter.Invalidate();
        }
    }
    void SetAiOptions(bool read,bool alert){
        SaveData(aiPrefs,!read?"off":alert?"alerts":"on");
        aiRead=read;aiAlert=alert;
        if(!aiRead){
            if(aiWatcher!=null)aiWatcher.Dispose();
            aiWatcher=null;additional.Clear();aiRecords.Clear();initialAi=true;
            lock(touched)touched.Clear();
        }
        nextAi=scanAt=0;TickAi();
    }
}
