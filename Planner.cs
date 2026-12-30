using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;

sealed partial class NaiwaIsland {
    public sealed class Plan {
        public string kind,title,room;
        public DateTime start,until,notified;
        public int lead,minutes;
        public bool weekly,done,noDeadline,silent;
        public Plan Copy(){return (Plan)MemberwiseClone();}
        public DateTime Next(DateTime now){
            if(!weekly||now<start)return start;
            var last=Math.Max(0,Math.Floor((until.Date-start.Date).TotalDays/7));
            var day=start.AddDays(7*Math.Min(last,Math.Floor((now-start).TotalDays/7)));
            if(day.AddMinutes(Math.Max(15,minutes))<now && day.AddDays(7).Date<=until.Date)day=day.AddDays(7);
            return day;
        }
        public bool Due(DateTime now){
            var at=Next(now);
            return !noDeadline&&!silent&&!done&&notified!=at&&now>=at.AddMinutes(-lead)&&now<=at.AddMinutes(Math.Max(minutes,15));
        }
        public string Line(DateTime now) {
            var when=Next(now);
            string due=noDeadline?"":(when.AddMinutes(minutes)<now&&!done?"已逾期 ":"")+when.ToString("MM/dd HH:mm")+
                (minutes>0?"–"+when.AddMinutes(minutes).ToString("HH:mm"):"")+(weekly?" ↻":"");
            return (done?"已完成   ":"")+title+(due==""?"":"    ·    "+due)+(string.IsNullOrWhiteSpace(room)?"":"    ·    "+room);
        }
    }
    static readonly string planPath=Path.Combine(dataRoot,"schedule.json");
    List<Plan> plans=new List<Plan>();
    static bool InChecklist(Plan item){return item.kind=="日程"||item.kind=="待办";}
    readonly Timer pulse=new Timer{Interval=1000};
    DateTime lastMinute;
    bool planFault;
    static void SaveData(string path,string text){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(tmp,text);
            if(File.Exists(path))File.Replace(tmp,path,path+".bak");else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void SavePlans(){
        if(planFault)throw new IOException("日程读取失败，已保护原数据。请检查 schedule.json 和 .bak。");
        SaveData(planPath,new JavaScriptSerializer().Serialize(plans));
    }
    void StartDesk(){
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        try{
            if(File.Exists(planPath)){
                var saved=new JavaScriptSerializer().Deserialize<List<Plan>>(File.ReadAllText(planPath));
                if(saved==null || saved.Any(p=>p==null||(!InChecklist(p)&&p.kind!="课程"&&p.kind!="考试")||p.start.Year<1900||p.start.Year>9900||
                    p.minutes<0||p.minutes>1440||p.lead<0||p.lead>10080))throw new IOException();
                foreach(var p in saved){
                    p.start=p.start.ToLocalTime();p.until=p.until.ToLocalTime();
                    if(p.notified!=DateTime.MinValue)p.notified=p.notified.ToLocalTime();
                }
                plans=saved;
            }
        }catch(Exception){planFault=true;}
        pulse.Tick+=delegate{TickDesk();};
        pulse.Start();
        StartAi();
    }
    void TickDesk(){
        var now=DateTime.Now;
        if(now.Minute!=lastMinute.Minute||now.Date!=lastMinute.Date || Math.Abs((now-lastMinute).TotalSeconds)>60){
            lastMinute=now;RefreshAgenda();
            RefreshTodos();
            if(btPanel!=null&&!btPanel.IsDisposed)RefreshDevices();
        }
        if(!fullscreenHidden){
            foreach(var p in plans.Where(x=>InChecklist(x)&&x.Due(now))){
                p.notified=p.Next(now);
                try{SavePlans();}catch(Exception){planFault=true;}
                PushCard("清单提醒"+"  ·  "+p.notified.ToString("HH:mm"),p.title+"  "+p.room,OpenTodos);
            }
        }
        TickCards();
        TickAi();
    }
    Label Caption(Control f,string text,int x,int y,int w,int h,bool gold=false){
        return Add(f,new Label{Text=text,AutoEllipsis=true,ForeColor=gold?accent:foreground,TextAlign=ContentAlignment.MiddleLeft},x,y,w,h);
    }
    readonly Queue<Action> cards=new Queue<Action>();
    Panel visibleCard;
    Label cardHeading,cardBody,cardDismiss;
    long cardUntil;
    float cardHeight;
    void DismissCard(){
        if(visibleCard!=null){visibleCard.Dispose();visibleCard=null;}
        update.Interval=16;
    }
    void PushCard(string heading,string body,Action open){
        cards.Enqueue(delegate{
            var f=visibleCard=new Panel{BackColor=secondary,ForeColor=foreground,Font=pageFont,Visible=false,Cursor=Cursors.Hand};
            cardHeading=Caption(f,heading,14,3,130,25,true);
            cardBody=Caption(f,body,14,28,140,25);
            cardDismiss=Caption(f,"×",140,3,23,25);
            cardDismiss.Click+=delegate{DismissCard();};
            EventHandler click=delegate{DismissCard();open();};cardHeading.Click+=click;cardBody.Click+=click;f.Click+=click;
            hints.SetToolTip(cardBody,body);
            cardUntil=clock.ElapsedMilliseconds+12000;
            Controls.Add(f);f.BringToFront();update.Interval=16;
        });
    }
    void PositionCard(){
        if(visibleCard==null)return;
        int w=Px(width);
        visibleCard.SetBounds(PrimaryPixelLeft,Px(height),w,Px(61));
        cardHeading.Width=Math.Max(1,w-Px(48));cardBody.Width=Math.Max(1,w-Px(30));
        cardDismiss.Left=w-Px(29);
        visibleCard.Visible=cardHeight>4&&w>Px(110);
    }
    void TickCards(){
        if(visibleCard!=null){
            if(fullscreenHidden||clock.ElapsedMilliseconds>cardUntil)DismissCard();else return;
        }
        if(!fullscreenHidden&&cards.Count>0)cards.Dequeue()();
    }
    bool ChangePlan(Plan old,Plan item){
        var before=plans;
        plans=new List<Plan>(before);
        if(old==null)plans.Add(item);
        else if(item==null)plans.Remove(old);
        else {int index=plans.IndexOf(old);if(index<0){plans=before;return false;}plans[index]=item;}
        try{SavePlans();}catch(Exception ex){plans=before;MessageBox.Show(this,ex.Message,"保存失败");return false;}
        RefreshAgenda();RefreshTodos();return true;
    }
}
