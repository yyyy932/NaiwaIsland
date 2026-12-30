using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

sealed partial class NaiwaIsland : IMessageFilter {
    const int HomeWidth=590,HomeHeight=168;
    bool AgendaHome { get { return page==null && expanded && !musicPrimary && !noticePrimary &&
        !soundView && !brightnessView && !locationView && !timerView; } }
    AgendaPanel agenda;
    sealed class AgendaPanel:Panel {
        public AgendaPanel(){DoubleBuffered=true;TabStop=false;}
    }
    Plan[] agendaItems=new Plan[0];
    int agendaHover=-1,agendaOffset,wheelCarry;
    Plan checkedRow;
    int checkedIndex;
    readonly Timer checkFlash=new Timer{Interval=700};
    void FinishCheck(){
        checkFlash.Stop();checkedRow=null;RefreshAgenda();
    }
    bool IMessageFilter.PreFilterMessage(ref Message message){
        if(message.Msg!=0x020A||!agendaShown||fullscreenHidden||IsDisposed||!agenda.Visible)return false;
        long pos=message.LParam.ToInt64();
        var local=agenda.PointToClient(new Point(unchecked((short)pos),unchecked((short)(pos>>16))));
        if(!agenda.ClientRectangle.Contains(local))return false;
        ScrollAgenda(unchecked((short)(message.WParam.ToInt64()>>16)),local);
        return true;
    }
    void ScrollAgenda(int delta,Point pt){
        if(checkedRow!=null)FinishCheck();
        if(agendaItems.Length<=3){wheelCarry=0;return;}
        wheelCarry+=delta;
        int steps=wheelCarry/120;
        wheelCarry%=120;
        agendaOffset=Math.Max(0,Math.Min(agendaItems.Length-3,agendaOffset-steps));
        agendaHover=AgendaHit(pt);agenda.Invalidate();
    }
    void CompleteAgenda(int index){
        if(index<0||index>=agendaItems.Length)return;
        var item=agendaItems[index];
        if(!plans.Contains(item))return;
        var changed=item.Copy();changed.done=!item.done;
        if(checkedRow!=null){checkFlash.Stop();checkedRow=null;}
        if(changed.done){checkedRow=changed;checkedIndex=index;}
        if(!ChangePlan(item,changed)){FinishCheck();return;}
        if(changed.done)checkFlash.Start();
    }
    bool agendaShown;
    void InitializeAgenda(){
        agenda=new AgendaPanel{BackColor=background,ForeColor=foreground,AccessibleName="点击清单标题查看全部事项，勾选完成，滚轮上下查看",
            Bounds=new Rectangle(Px(13),Px(10),Px(224),Px(148)),Visible=false,Cursor=Cursors.Hand};
        Controls.Add(agenda);
        checkFlash.Tick+=delegate{FinishCheck();};
        Application.AddMessageFilter(this);
        Disposed+=delegate{Application.RemoveMessageFilter(this);checkFlash.Dispose();};
        agenda.Paint+=delegate(object s,PaintEventArgs e){DrawAgenda(e.Graphics);};
        agenda.MouseMove+=delegate(object s,MouseEventArgs e){
            int hit=AgendaHit(e.Location);
            if(hit!=agendaHover){agendaHover=hit;agenda.Invalidate();}
        };
        agenda.MouseLeave+=delegate{agendaHover=-1;agenda.Invalidate();};
        agenda.MouseClick+=delegate(object s,MouseEventArgs e){
            if(e.Button!=MouseButtons.Left)return;
            int hit=AgendaHit(e.Location);
            if(hit>=0&&e.X<Px(29))CompleteAgenda(hit);
            else OpenAgendaHit(hit);
        };
    }
    int AgendaHit(Point pt){
        if(pt.Y<Px(38))return pt.X>=Px(180)?-2:-3;
        if(agendaItems.Length==0)return -2;
        int row=(int)Math.Floor((pt.Y/scale-38)/35);
        int index=agendaOffset+row;
        return row>=0&&row<3&&index<agendaItems.Length?index:-3;
    }
    void OpenAgendaHit(int hit){
        var item=hit>=0&&hit<agendaItems.Length?agendaItems[hit]:null;
        if(checkedRow!=null)FinishCheck();
        OpenTodos();
        if(hit==-3){taskFilter=0;RefreshTodos();}
        if(hit==-2)EditTodo(null);
        else if(item!=null&&plans.Contains(item))EditTodo(item);
    }
    void SyncAgenda(){
        bool ready=AgendaHome&&width>=HomeWidth-8&&height>=HomeHeight-5;
        if(ready&&!agendaShown){wheelCarry=0;RefreshAgenda();}
        agendaShown=ready;agenda.Visible=ready;
        timerEntry.Top=soundEntry.Top=brightnessEntry.Top=locationEntry.Top=Px(22);
        screenOffEntry.Top=Px(64);
        for(int i=0;i<extensions.Count;i++)extensions[i].Top=Px(i<2?64:106);
    }
    void RefreshAgenda(){
        if(agenda==null||agenda.IsDisposed)return;
        var now=DateTime.Now;
        var items=plans.Where(p=>InChecklist(p)&&!p.done)
            .OrderBy(p=>p.noDeadline?DateTime.MaxValue:p.Next(now)).ToList();
        if(checkedRow!=null&&plans.Contains(checkedRow))items.Insert(Math.Min(checkedIndex,items.Count),checkedRow);
        agendaItems=items.ToArray();
        agendaOffset=Math.Min(agendaOffset,Math.Max(0,agendaItems.Length-3));
        agendaHover=-1;
        agenda.Invalidate();
    }
    void DrawAgenda(Graphics g){
        var state=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        g.ScaleTransform(scale,scale);
        var now=DateTime.Now;
        using(var bold=new Font("Microsoft YaHei UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var text=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))
        using(var small=new Font("Microsoft YaHei UI",11.5f,GraphicsUnit.Pixel))
        using(var muted=new SolidBrush(Ink.Sub))
        using(var gold=new SolidBrush(accent))
        using(var regular=new SolidBrush(foreground))
        using(var rule=new Pen(Ink.Rule))
        using(var format=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter,LineAlignment=StringAlignment.Center}){
            g.DrawLine(rule,221,12,221,136);
            if(agendaHover==-3){
                var header=g.Save();g.TranslateTransform(1,2);
                using(var highlight=Rounded(52,30,12))using(var bg=new SolidBrush(secondary))g.FillPath(bg,highlight);
                g.Restore(header);
            }
            g.DrawString("清单",bold,gold,7,6);
            using(var arrow=new Pen(accent,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
                g.DrawLines(arrow,new[]{new PointF(43,13),new PointF(47,17),new PointF(43,21)});
            g.DrawString(now.ToString(agendaItems.Length>3?"M月d日":"M月d日  ddd",System.Globalization.CultureInfo.GetCultureInfo("zh-CN")),small,muted,57,10);
            using(var fill=new SolidBrush(agendaHover==-2?Ink.Type:accent))
            using(var plus=new Pen(background,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                g.FillEllipse(fill,182,4,26,26);g.DrawLine(plus,190,17,200,17);g.DrawLine(plus,195,12,195,22);
            }
            g.DrawLine(rule,8,36,208,36);
            if(agendaItems.Length>3){
                float thumb=Math.Max(10,300f/agendaItems.Length);
                float top=41+(100-thumb)*agendaOffset/(agendaItems.Length-3);
                g.FillRectangle(muted,212,41,1,100);
                g.FillRectangle(gold,211,top,3,thumb);
                g.DrawString((agendaOffset+1)+"–"+(agendaOffset+3)+"/"+agendaItems.Length,small,muted,new RectangleF(117,1,64,32),format);
            }
            if(agendaItems.Length==0){
                Tile(g,6,54,198,76,14,Ink.Paper,Ink.Rule);
                Tile(g,17,72,38,38,14,Ink.Lift,Color.Transparent);
                PaintTool(g,ToolIcon.Todo,36,91,40,Ink.Leaf);
                g.DrawString(planFault?"日程读取失败":"清单还是空的",text,regular,64,70);
                g.DrawString(planFault?"请检查本地文件":"点击添加一件事",small,muted,64,94);
            }
            for(int i=agendaOffset;i<Math.Min(agendaOffset+3,agendaItems.Length);i++){
                var item=agendaItems[i];var at=item.Next(now);
                float y=39+35*(i-agendaOffset);
                if(agendaHover==i)Tile(g,1,y+1,206,31,10,Ink.Lift,Color.Transparent);
                bool late=!item.noDeadline&&at.AddMinutes(item.minutes)<now;
                string stamp=item.done?"已完成":item.noDeadline?"":late?"已逾期":at<=now?"进行中":at.Date==now.Date?at.ToString("HH:mm"):
                    (at.Date==now.Date.AddDays(1)?"明天 ":at.ToString("M/d "))+at.ToString("HH:mm");
                using(var ink=new SolidBrush(late&&!item.done?Color.FromArgb(255,158,117):accent))
                using(var pen=new Pen(item.done?background:agendaHover==i?accent:Ink.Sub,1.5f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                    var check=g.Save();g.TranslateTransform(7,y+9);
                    using(var path=Rounded(15,15,4)){
                        if(item.done){
                            g.FillPath(gold,path);
                            g.DrawLines(pen,new[]{new PointF(3,8),new PointF(6,11),new PointF(12,4)});
                        }else g.DrawPath(pen,path);
                    }
                    g.Restore(check);
                    float span=stamp.Length==0?0:Math.Min(85,g.MeasureString(stamp,small).Width+11);
                    float available=174-span;
                    g.DrawString(item.title,text,item.done?muted:regular,new RectangleF(30,y,available,33),format);
                    if(item.done)g.DrawLine(rule,31,y+17,31+Math.Min(available,g.MeasureString(item.title,text).Width),y+17);
                    if(span>0){
                        Tile(g,207-span,y+6,span,22,8,Ink.Mix(background,ink.Color,.12f),Color.Transparent);
                        format.Alignment=StringAlignment.Center;
                        g.DrawString(stamp,small,ink,new RectangleF(207-span,y+1,span,31),format);
                        format.Alignment=StringAlignment.Near;
                    }
                }
            }
        }
        g.Restore(state);
    }
}
