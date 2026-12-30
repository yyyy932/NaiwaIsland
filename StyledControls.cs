using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
sealed partial class NaiwaIsland {
    static void PaintSelect(Graphics g,Control field,string value,bool calendar){
        using(var b=new SolidBrush(Ink.Base))g.FillRectangle(b,0,0,field.Width,field.Height);
        var s=g.DpiX/96f;
        int w=field.Width,h=field.Height;
        Tile(g,1,1,w-3,h-3,8*s,Ink.Paper,field.Focused?Ink.Gold:Ink.Rule);
        var c=field.Enabled?Ink.Type:Ink.Sub;
        TextRenderer.DrawText(g,value,field.Font,new Rectangle((int)(7*s),0,w-(int)(36*s),h),c,
            TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        if(calendar)PaintTool(g,ToolIcon.Calendar,w-16*s,h/2f,27*s,field.Enabled?Ink.Gold:Ink.Sub);
        else using(var p=new Pen(Ink.Gold,1.6f*s){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
            g.DrawLines(p,new[]{new PointF(w-20*s,h/2f-2*s),new PointF(w-16*s,h/2f+2*s),new PointF(w-12*s,h/2f-2*s)});
        }
    }
    sealed class LanguageChoice:ComboBox{
        public LanguageChoice(){DrawMode=DrawMode.OwnerDrawFixed;Cursor=Cursors.Hand;}
        protected override void OnDrawItem(DrawItemEventArgs e){
            if(e.Index<0||e.Index>=Items.Count)return;
            bool sel=(e.State&DrawItemState.Selected)!=0;
            using(var b=new SolidBrush(sel?Ink.Lift:Ink.Paper))e.Graphics.FillRectangle(b,e.Bounds);
            var r=e.Bounds;r.Inflate(-5,0);
            TextRenderer.DrawText(e.Graphics,GetItemText(Items[e.Index]),Font,r,sel?Ink.Gold:Ink.Type,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
        }
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(IsHandleCreated&&!IsDisposed&&(m.Msg==15||(m.Msg==0x318||m.Msg==0x317)&&m.WParam!=IntPtr.Zero)){
                using(var g=m.Msg==15?CreateGraphics():Graphics.FromHdc(m.WParam))PaintSelect(g,this,Text,false);
            }
        }
        protected override void OnDropDownClosed(EventArgs e){base.OnDropDownClosed(e);Invalidate();}
        protected override void OnSelectedIndexChanged(EventArgs e){base.OnSelectedIndexChanged(e);Invalidate();}
    }
    sealed class DateChoice:DateTimePicker{
        public DateChoice(){CalendarForeColor=Ink.Type;CalendarMonthBackground=Ink.Paper;CalendarTitleBackColor=Ink.Lift;CalendarTitleForeColor=Ink.Gold;}
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if(!Focused&&IsHandleCreated&&!IsDisposed&&(m.Msg==15||(m.Msg==0x318||m.Msg==0x317)&&m.WParam!=IntPtr.Zero)){
                using(var g=m.Msg==15?CreateGraphics():Graphics.FromHdc(m.WParam))PaintSelect(g,this,Text,true);
            }
        }
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    }
    sealed class StepInput:NumericUpDown{
        public StepInput(){
            BorderStyle=BorderStyle.None;
            foreach(Control c in Controls)if(!(c is TextBoxBase))c.Paint+=delegate(object sender,PaintEventArgs args){
                var part=(Control)sender;
                var g=args.Graphics;g.Clear(Ink.Paper);
                float x=part.Width/2f,y=part.Height/2f,d=Math.Min(x,y)*.36f;
                g.SmoothingMode=SmoothingMode.AntiAlias;
                using(var p=new Pen(Enabled?Ink.Gold:Ink.Sub,1.45f*g.DpiX/96f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round}){
                    foreach(int dir in new[]{1,-1})
                        g.DrawLines(p,new[]{new PointF(x-d,y+dir*d),new PointF(x,y+dir*2*d),new PointF(x+d,y+dir*d)});
                }
            };
        }
    }
    sealed class BudgetStrip:Control {
        public Budget Value;
        public Color Hue;
        public BudgetStrip(){DoubleBuffered=true;BackColor=Ink.Base;TabStop=false;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;
            var s=g.DpiX/96f;g.ScaleTransform(s,s);
            float w=Width/s;
            if(Value==null)return;
            double left=Math.Min(100,Math.Max(0,100-Value.used_percent));
            bool valid=Value.resets_at>0&&Value.resets_at<253402214400L&&Value.window_minutes>0;
            var reset=valid?new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(Value.resets_at).ToLocalTime():DateTime.MinValue;
            bool noReset=Value.resets_at==0&&Value.observed>0;
            bool live=noReset||valid&&reset>DateTime.Now;
            var tone=live?(left<15?Ink.Coral:Hue):Ink.Sub;
            var m=Value.window_minutes;
            string range=m%1440==0?m/1440+" 天":m%60==0?m/60+" 小时":m+" 分钟";
            Tile(g,1,1,w-3,Height/s-3,14,Ink.Paper,Ink.Rule);
            using(var head=new Font("Microsoft YaHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var number=new Font("Segoe UI",24,FontStyle.Bold,GraphicsUnit.Pixel))
            using(var sub=new Font("Microsoft YaHei UI",12,GraphicsUnit.Pixel))
            using(var pale=new SolidBrush(Ink.Type))
            using(var dim=new SolidBrush(Ink.Sub))
            using(var color=new SolidBrush(tone))
            using(var fmt=new StringFormat{Alignment=StringAlignment.Far}){
                g.DrawString(range+"额度",head,pale,13,10);
                g.DrawString(noReset?"未提供重置时间":live?reset.ToString("MM 月 dd 日  HH:mm")+" 重置":valid?"等待额度更新":"暂时无法读取重置时间",sub,dim,13,33);
                g.DrawString(live?left.ToString("0.#")+"%":"—",number,color,new RectangleF(w-130,11,115,39),fmt);
                Tile(g,15,60,w-30,6,3,Ink.Lift,Color.Transparent);
                if(live)Tile(g,15,60,Math.Max(left>0?2:0,(w-30)*(float)left/100),6,3,tone,Color.Transparent);
            }
        }
    }
    void PaintWarmHeader(Graphics g,string title){
        if(width<300||height<45)return;
        using(var f=new Font("Microsoft YaHei UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var ink=new SolidBrush(SoundInk))
        using(var align=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center})
            g.DrawString(title,f,ink,new RectangleF(0,2,width,38),align);
        using(var pen=new Pen(Color.FromArgb(56,SoundInk)))g.DrawLine(pen,18,42,width-18,42);
    }
}
