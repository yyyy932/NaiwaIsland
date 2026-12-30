using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
sealed partial class NaiwaIsland {
    sealed class IslandToggle:CheckBox {
        public IslandToggle(){DoubleBuffered=true;Cursor=Cursors.Hand;}
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float s=g.DpiX/96f;
            var saved=g.Save();g.TranslateTransform(Width-32*s,Height/2f-8*s);g.ScaleTransform(s,s);
            var gold=Ink.Leaf;
            using(var track=Rounded(29,16,8))
            using(var fill=new SolidBrush(Checked?gold:Ink.Lift))
            using(var dot=new SolidBrush(Checked?Color.FromArgb(53,37,14):Color.FromArgb(201,182,147))){
                g.FillPath(fill,track);g.FillEllipse(dot,Checked?15.5f:2.5f,2.5f,11,11);
            }
            g.Restore(saved);
            int left=1;
            TextRenderer.DrawText(g,Text,Font,new Rectangle(left,0,Math.Max(1,Width-(int)(39*s)),Height),Enabled?ForeColor:Ink.Sub,
                TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle,ForeColor,BackColor);
        }
    }
    void StyleList(ListBox box){
        box.DrawMode=DrawMode.OwnerDrawFixed;
        box.ItemHeight=Px(34);
        box.DrawItem+=delegate(object sender,DrawItemEventArgs e){
            if(e.Index<0||e.Index>=box.Items.Count)return;
            bool selected=(e.State&DrawItemState.Selected)!=0;
            string value=box.GetItemText(box.Items[e.Index]);
            using(var fill=new SolidBrush(secondary))e.Graphics.FillRectangle(fill,e.Bounds);
            if(selected){
                var row=e.Bounds;row.Inflate(-Px(1),-Px(1));
                Tile(e.Graphics,row.X,row.Y,row.Width-1,row.Height-1,Px(8),Ink.Mix(Ink.Paper,accent,.13f),box.Focused?accent:Ink.Rule);
            }
            var rect=e.Bounds;rect.Inflate(-Px(9),0);
            TextRenderer.DrawText(e.Graphics,value,box.Font,rect,selected?accent:foreground,
                TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
        };
    }
    void UpdateExtent(ListBox box){
        if(!box.HorizontalScrollbar)return;
        int widest=0;
        foreach(object item in box.Items)widest=Math.Max(widest,TextRenderer.MeasureText(box.GetItemText(item),box.Font).Width);
        box.HorizontalExtent=widest+Px(22);
    }
}
