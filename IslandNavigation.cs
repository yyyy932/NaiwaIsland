using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using System.Collections.Generic;

sealed partial class NaiwaIsland {
    enum ToolIcon {None,Calendar,Activity,Translate,Todo,Files,Clipboard,Bluetooth,Settings,Lyrics}
    static void PaintTool(Graphics g,ToolIcon icon,float x,float y,float size,Color tint){
        var saved=g.Save();
        g.TranslateTransform(x,y);g.ScaleTransform(size/34f,size/34f);
        using(var p=new Pen(tint,1.45f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round})
        using(var ink=new SolidBrush(tint)){
            switch(icon){
                case ToolIcon.Calendar:
                    IconBox(g,p,-7,-6,14,13,2);
                    g.DrawLine(p,-7,-2,7,-2);g.DrawLine(p,-3.5f,-8,-3.5f,-4);g.DrawLine(p,3.5f,-8,3.5f,-4);
                    g.DrawLines(p,new[]{new Point(-3,2),new Point(-1,4),new Point(3,0)});break;
                case ToolIcon.Translate:
                    g.DrawLine(p,-8,-5,2,-5);g.DrawLine(p,-3,-8,-3,-5);
                    g.DrawBezier(p,0,-5,-1,0,-4,3,-8,4);
                    g.DrawBezier(p,-6,-2,-5,0,-3,2,-1,3);
                    g.DrawLines(p,new[]{new Point(0,8),new Point(4,-2),new Point(8,8)});
                    g.DrawLine(p,2,4,6,4);break;
                case ToolIcon.Activity:
                    g.DrawArc(p,-7,-7,14,14,20,140);g.DrawArc(p,-7,-7,14,14,200,140);
                    g.DrawLines(p,new[]{new Point(-8,0),new Point(-4,0),new Point(-2,-4),new Point(1,4),new Point(3,0),new Point(8,0)});break;
                case ToolIcon.Todo:
                    for(int row=-5;row<=5;row+=5){
                        g.DrawLines(p,new[]{new Point(-8,row),new Point(-6,row+2),new Point(-3,row-2)});
                        g.DrawLine(p,0,row,7,row);
                    }break;
                case ToolIcon.Files:
                    g.DrawLines(p,new[]{new Point(-7,5),new Point(-7,-6),new Point(-2,-6),new Point(0,-4),new Point(6,-4),new Point(6,-1)});
                    g.DrawPolygon(p,new[]{new Point(-7,6),new Point(-5,-1),new Point(8,-1),new Point(6,6)});break;
                case ToolIcon.Clipboard:
                    IconBox(g,p,-6,-6,12,14,2);
                    using(var b=new SolidBrush(Color.FromArgb(37,31,24)))g.FillRectangle(b,-3,-7,6,3);
                    IconBox(g,p,-3,-8,6,4,1.5f);
                    g.DrawLine(p,-3,0,3,0);g.DrawLine(p,-3,4,1,4);break;
                case ToolIcon.Bluetooth:
                    g.DrawLines(p,new[]{new Point(-5,-5),new Point(5,4),new Point(0,8),new Point(0,-8),new Point(5,-4),new Point(-5,5)});break;
                case ToolIcon.Settings:
                    var teeth=new PointF[32];
                    for(int n=0;n<32;n++){double angle=n*Math.PI/16-Math.PI/32;float radius=(n%4<2)?8:6;
                        teeth[n]=new PointF(radius*(float)Math.Cos(angle),radius*(float)Math.Sin(angle));}
                    g.DrawPolygon(p,teeth);g.DrawEllipse(p,-2.5f,-2.5f,5,5);break;
                case ToolIcon.Lyrics:
                    g.DrawLine(p,4,-7,4,4);g.DrawLine(p,4,-7,8,-5);g.FillEllipse(ink,-2,2,7,5);
                    g.DrawLine(p,-8,-5,0,-5);g.DrawLine(p,-8,-1,-2,-1);g.DrawLine(p,-8,3,-5,3);break;
            }
        }
        g.Restore(saved);
    }
    static void IconBox(Graphics g,Pen p,float x,float y,float w,float h,float radius){
        var saved=g.Save();g.TranslateTransform(x,y);
        using(var shape=Rounded(w,h,radius))g.DrawPath(p,shape);
        g.Restore(saved);
    }
    readonly ToolTip hints=new ToolTip{InitialDelay=260,ReshowDelay=90,AutoPopDelay=4500,ShowAlways=true};
    readonly List<PillButton> extensions=new List<PillButton>();
    void Tool(ToolIcon id,string name,int col,int row,Action open){
        var b=(PillButton)MakeButton("",114+42*col,5+42*row,34,34,delegate{open();});
        b.Glyph=id;b.AccessibleName=name;hints.SetToolTip(b,name);extensions.Add(b);
    }
    void InitializeTools(){
        InitializeAgenda();
        foreach(var b in new[]{timerEntry,soundEntry,brightnessEntry,locationEntry,screenOffEntry})hints.SetToolTip(b,b.AccessibleName);
        Tool(ToolIcon.Activity,"AI 额度",1,1,OpenAi);
        extensions[0].Left=Px(177);
        Tool(ToolIcon.Translate,"框选翻译",3,1,OpenTranslate);
        Tool(ToolIcon.Files,"文件置物架",0,2,delegate{OpenDrawer(false);});
        Tool(ToolIcon.Clipboard,"剪贴板历史",1,2,delegate{OpenDrawer(true);});
        Tool(ToolIcon.Bluetooth,"蓝牙电量",2,2,OpenBluetooth);
        Tool(ToolIcon.Settings,"设置中心",3,2,Settings);
    }

    sealed class IslandPage:Panel {
        public NaiwaIsland Host;
        public string Heading;
        public ToolIcon Glyph;
        public int BodyHeight;
        public IslandPage Previous;
        public Button AcceptButton;
        public IslandPage(){DoubleBuffered=true;Visible=false;}
        protected override void OnPaint(PaintEventArgs e){
            base.OnPaint(e);
            if(this==Host.settings){
                using(var p=new Pen(Ink.Rule))foreach(int top in new[]{222,336})e.Graphics.DrawLine(p,Host.Px(20),Host.Px(top),Width-Host.Px(20),Host.Px(top));
            }
            foreach(Control field in Controls){
                if(!field.Visible||!(field is TextBox||field is ListBox||field is NumericUpDown))continue;
                int dx=Host.Px(field is ListBox?4:8),dy=Host.Px(field is ListBox?4:5);
                var bounds=field.Bounds;bounds.Inflate(dx,dy);
                Tile(e.Graphics,bounds.X+1,bounds.Y+1,bounds.Width-3,bounds.Height-3,Host.Px(10),Ink.Paper,
                    field.ContainsFocus?Ink.Gold:Ink.Rule);
            }
        }
        public void Close(){if(!IsDisposed&&Host.page==this)Host.ReturnPage();}
        public void Activate(){Host.RevealPage(this);}
    }
    IslandPage page;
    readonly Font pageFont=new Font("Microsoft YaHei UI",10);
    IslandPage NewPage(string name,int h,ToolIcon icon){
        var f=new IslandPage{Host=this,Heading=name,Glyph=icon,BodyHeight=h,BackColor=background,
            ForeColor=foreground,Font=pageFont,AccessibleName=name,TabStop=false};
        f.Size=new Size(Px(420),Px(h));return f;
    }
    void Present(IslandPage f,bool child=false){
        if(noticePrimary)SetNoticePrimary(false);
        if(musicPrimary)SetMusicPrimary(false);
        if(page!=null&&child){page.Visible=false;f.Previous=page;}
        else {
            ClearPages();
            SetExpanded(true);
            timerView=false;
        }
        page=f;Controls.Add(f);f.BringToFront();SyncControls();Invalidate(true);update.Interval=16;
    }
    void RevealPage(IslandPage f){
        while(page!=null&&page!=f)ReturnPage();
        if(page==f)Activate();
    }
    void ClearPages(){
        while(page!=null){var outgoing=page;page=outgoing.Previous;outgoing.Dispose();}
    }
    void ReturnPage(){
        if(page==null)return;
        var old=page;page=old.Previous;old.Dispose();
        if(page==null){SetExpanded(true);}
        else{SyncControls();Invalidate(true);}
        update.Interval=16;
    }
    int PageHeight { get {return Math.Min(page.BodyHeight+48,Math.Max(185,(int)(Screen.FromControl(this).WorkingArea.Height/scale)-22));} }
    void SyncPage(){
        bool active=page!=null&&expanded&&!musicPrimary&&!noticePrimary;
        foreach(var b in extensions)b.Visible=!active&&timerEntry.Visible&&height>=124;
        if(!active)return;
        close.Left=NoticeInset+Px(width-41);
        back.Left=NoticeInset+Px(14);
        close.Visible=back.Visible=height>=42&&width>=310;
        int available=PageHeight-48;
        page.AutoScroll=available<page.BodyHeight;
        page.Bounds=new Rectangle(NoticeInset+Px(1),Px(44),Px(418),Px(available));
        if(page.Region==null||page.Tag==null||(int)page.Tag!=available){
            using(var path=Rounded(page.Width-1,Px(available+40),Px(22)))
            using(var shift=new Matrix()){
                shift.Translate(0,-Px(36));path.Transform(shift);
                var previous=page.Region;page.Region=new Region(path);if(previous!=null)previous.Dispose();
                page.Tag=available;
            }
        }
        page.Visible=width>=410&&height>=Math.Min(110,PageHeight-4);
        if(visibleCard!=null)visibleCard.BringToFront();
    }
    void PaintPage(Graphics g){
        using(var fill=new SolidBrush(background))g.FillRectangle(fill,0,0,width,height);
        using(var shape=Rounded(width-1,height-1,Math.Min(23,(height-1)/2)))
        using(var outline=new Pen(Color.FromArgb(117,94,68)))g.DrawPath(outline,shape);
        if(width<310||height<42)return;
        using(var font=new Font("Microsoft YaHei UI",15,FontStyle.Bold,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(foreground))
        using(var line=new Pen(Color.FromArgb(73,58,40))){
            float left=(width-g.MeasureString(page.Heading,font).Width-25)/2;
            var hue=IconColor(page.Glyph);
            Tile(g,left-6,8,28,28,10,Ink.Mix(background,hue,.14f),Color.Transparent);
            PaintTool(g,page.Glyph,left+8,22,32,hue);
            g.DrawString(page.Heading,font,brush,left+28,11);
            g.DrawLine(line,17,43,width-17,43);
        }
    }
}
