using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

sealed partial class NaiwaIsland {
    static class Ink {
        public static readonly Color Base=Color.FromArgb(25,23,22),Paper=Color.FromArgb(39,36,33),
            Lift=Color.FromArgb(55,50,43),Rule=Color.FromArgb(78,69,57),
            Type=Color.FromArgb(250,243,224),Sub=Color.FromArgb(199,188,169),
            Gold=Color.FromArgb(255,214,128),Leaf=Color.FromArgb(183,217,161),
            Mist=Color.FromArgb(162,210,222),Peach=Color.FromArgb(250,179,144),
            Plum=Color.FromArgb(205,189,237),Coral=Color.FromArgb(255,160,141);
        public static Color Mix(Color a,Color b,float t){
            return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));
        }
    }
    static Color IconColor(ToolIcon glyph){
        switch(glyph){
            case ToolIcon.Activity:case ToolIcon.Todo:return Ink.Leaf;
            case ToolIcon.Translate:case ToolIcon.Clipboard:return Ink.Plum;
            case ToolIcon.Bluetooth:return Ink.Mist;
            case ToolIcon.Settings:return Ink.Type;
            default:return Ink.Gold;
        }
    }
    static void Tile(Graphics g,float x,float y,float w,float h,float r,Color fill,Color edge){
        if(w<2||h<2)return;
        var st=g.Save();g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TranslateTransform(x,y);
        using(var path=Rounded(w,h,Math.Min(r,Math.Min(w,h)/2)))
        using(var paint=new SolidBrush(fill))
        using(var pen=new Pen(edge)){
            g.FillPath(paint,path);if(edge.A>0)g.DrawPath(pen,path);
        }
        g.Restore(st);
    }
    static void Bloom(Graphics g,float x,float y,float rx,float ry,Color color,int opacity){
        using(var path=new GraphicsPath()){
            path.AddEllipse(x-rx,y-ry,rx*2,ry*2);
            using(var fill=new PathGradientBrush(path)){
                fill.CenterPoint=new PointF(x,y);
                fill.CenterColor=Color.FromArgb(opacity,color);
                fill.SurroundColors=new[]{Color.FromArgb(0,color)};
                g.FillPath(fill,path);
            }
        }
    }
    static void Star(Graphics g,float x,float y,float r,Color c){
        using(var b=new SolidBrush(c)){
            float d=r*.26f;
            g.FillPolygon(b,new[]{new PointF(x,y-r),new PointF(x+d,y-d),new PointF(x+r,y),new PointF(x+d,y+d),
                new PointF(x,y+r),new PointF(x-d,y+d),new PointF(x-r,y),new PointF(x-d,y-d)});
        }
    }
    void BehindPortrait(Graphics g){
        float x=width/2+mascotX;
        if(!expanded||width<310||height<100)return;
        Bloom(g,x,mascotY+49,70,72,Ink.Gold,36);
        if(!AgendaHome||width<HomeWidth-6)return;
        using(var orbit=new Pen(Color.FromArgb(43,Ink.Gold),1)){
            g.DrawArc(orbit,x-52,32,104,104,211,95);
            g.DrawArc(orbit,x-52,32,104,104,322,54);
        }
        Star(g,x+37,39,4.5f,Ink.Gold);
        Star(g,x-42,63,3.0f,Ink.Leaf);
        Star(g,x+49,97,2.3f,Ink.Peach);
        Bloom(g,x,136,49,9,Ink.Gold,26);
    }
    static void PaintTransport(Graphics g,string label,int w,int h,bool enabled){
        var state=g.Save();
        g.TranslateTransform(w/2f,h/2f);g.ScaleTransform(h/32f,h/32f);
        using(var fill=new SolidBrush(!enabled?Color.FromArgb(155,147,134):label=="播放"||label=="暂停"?Ink.Gold:Ink.Type)){
            if(label=="暂停"){g.FillRectangle(fill,-5,-6,3.5f,12);g.FillRectangle(fill,1.5f,-6,3.5f,12);}
            else {
                if(label=="上一首")g.RotateTransform(180);
                g.FillPolygon(fill,new[]{new PointF(-4.8f,-6.6f),new PointF(5,0),new PointF(-4.8f,6.6f)});
                if(label!="播放")g.FillRectangle(fill,5,-6,2,12);
            }
        }
        g.Restore(state);
    }
    static void StyleMenu(ContextMenuStrip strip){
        strip.ShowImageMargin=false;strip.BackColor=Ink.Base;strip.ForeColor=Ink.Type;
        strip.Renderer=new IslandRenderer();
        strip.Padding=new Padding(5);
        foreach(ToolStripItem item in strip.Items){
            item.Padding=new Padding(8,5,10,5);
            item.ForeColor=item.Text.StartsWith("退出")?Ink.Coral:Ink.Type;
        }
    }
    sealed class IslandRenderer:ToolStripProfessionalRenderer {
        public IslandRenderer(){RoundedEdges=false;}
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Ink.Base);}
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item.Selected)Tile(e.Graphics,1,1,e.Item.Width-3,e.Item.Height-3,7,Ink.Lift,Ink.Rule);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
            using(var p=new Pen(Ink.Rule))e.Graphics.DrawRectangle(p,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=e.Item.Selected?Ink.Gold:e.Item.ForeColor;base.OnRenderItemText(e);
        }
    }
    sealed partial class PillButton {
        bool down;
        public Color Tint;
        protected override void OnMouseDown(MouseEventArgs e){down=e.Button==MouseButtons.Left;Invalidate();base.OnMouseDown(e);}
        protected override void OnMouseUp(MouseEventArgs e){down=false;Invalidate();base.OnMouseUp(e);}
        protected override void OnMouseCaptureChanged(EventArgs e){if(!Capture){down=false;Invalidate();}base.OnMouseCaptureChanged(e);}
        protected override void OnGotFocus(EventArgs e){Invalidate();base.OnGotFocus(e);}
        protected override void OnLostFocus(EventArgs e){Invalidate();base.OnLostFocus(e);}
        void Chrome(Graphics g){
            bool icon=ClockIcon||SunIcon||SpeakerIcon||PowerIcon||PinIcon||Glyph!=ToolIcon.None;
            bool destructive=Text=="删除"||Text=="清空"||Text=="确认删除";
            Color tint=!Tint.IsEmpty?Tint:Glyph!=ToolIcon.None?IconColor(Glyph):
                SpeakerIcon?Ink.Mist:PinIcon?Ink.Peach:PowerIcon?Ink.Coral:destructive?Ink.Coral:Ink.Gold;
            bool small=Text=="×"||Text.StartsWith("‹");
            bool hot=Enabled&&hovered;
            float s=Height/34f;
            var face=Primary?Ink.Gold:WarmPalette?Color.FromArgb(255,234,181):
                icon?Ink.Mix(Ink.Base,tint,hot?.28f:.123f):
                destructive?Ink.Mix(Ink.Base,Ink.Coral,hot?.22f:.105f):
                hot?Ink.Lift:small?Ink.Paper:Color.FromArgb(47,43,38);
            if(!Enabled)face=Ink.Paper;
            if(down)face=Ink.Mix(face,Ink.Base,.17f);
            if(OutlineOnly)face=Color.FromArgb(hot?214:165,Ink.Paper);
            Color edge=Focused&&ShowFocusCues?Ink.Type:hot?tint:Primary?Color.FromArgb(255,229,166):
                WarmPalette?Color.FromArgb(188,147,68):icon?Ink.Mix(Ink.Base,tint,.25f):Ink.Rule;
            float rad=Width<=Height+2?(Height-3)/2f:Math.Min(11*s,(Height-3)/2f);
            using(var path=Rounded(Width-3,Height-3,rad))
            using(var grad=new LinearGradientBrush(new Rectangle(0,0,Width,Height),
                Color.FromArgb(face.A,Ink.Mix(face,Color.White,Primary?.19f:.043f)),face,90f))
            using(var pen=new Pen(edge,Focused&&ShowFocusCues?2:1)){
                g.TranslateTransform(1.5f,1.5f);g.FillPath(grad,path);g.DrawPath(pen,path);g.ResetTransform();
            }
            if(Text=="×"){
                float x=Width/2f,y=Height/2f,d=4*s;
                using(var p=new Pen(hot?Ink.Coral:ForeColor,1.6f*s){StartCap=LineCap.Round,EndCap=LineCap.Round}){
                    g.DrawLine(p,x-d,y-d,x+d,y+d);g.DrawLine(p,x-d,y+d,x+d,y-d);
                }
            }
        }
    }
    sealed class QuietList:ListBox {
        public string EmptyMessage;
        protected override void WndProc(ref Message m){
            base.WndProc(ref m);
            if((m.Msg==15||m.Msg==0x318&&m.WParam!=IntPtr.Zero)&&Items.Count==0&&EmptyMessage!=null&&IsHandleCreated&&!IsDisposed){
                using(var g=m.Msg==15?CreateGraphics():Graphics.FromHdc(m.WParam)){
                    float s=g.DpiX/96f;
                    float x=ClientSize.Width/2f,y=ClientSize.Height/2f-10*s;
                    var parent=Parent as IslandPage;
                    g.SmoothingMode=SmoothingMode.AntiAlias;
                    if(ClientSize.Height>=72*s){
                        var glyph=parent==null?ToolIcon.Todo:parent.Glyph;
                        Tile(g,x-19*s,y-21*s,38*s,38*s,19*s,Ink.Lift,Color.Transparent);
                        PaintTool(g,glyph,x,y-2*s,38*s,IconColor(glyph));
                    }
                    TextRenderer.DrawText(g,EmptyMessage,Font,new Rectangle(0,(int)(y+19*s),ClientSize.Width,(int)(26*s)),Ink.Sub,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
                }
            }
        }
    }
}
