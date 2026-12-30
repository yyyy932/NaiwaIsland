using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using SkiaSharp;
sealed partial class NaiwaIsland {
    SKBitmap normalSkia, fadedSkia;
    Bitmap portraitLayer;
    bool skiaOff, layerExpanded;
    float layerX,layerY,layerW;
    static SKBitmap DecodePortrait(Image source){
        using(var stream=new MemoryStream()){
            source.Save(stream,ImageFormat.Png);
            return SKBitmap.Decode(stream.ToArray());
        }
    }
    bool DrawSkiaPortrait(Graphics g,float center){
        if(skiaOff)return false;
        try {
            int w=Math.Max(1,Px(width)),h=Math.Max(1,Px(height));
            if(portraitLayer==null || portraitLayer.Width!=w || portraitLayer.Height!=h ||
               layerExpanded!=expanded || layerW!=mascotWidth || layerX!=center || layerY!=mascotY){
                if(normalSkia==null)normalSkia=DecodePortrait(mascot);
                if(expanded && fadedSkia==null)fadedSkia=DecodePortrait(fadedMascot);
                if(portraitLayer!=null)portraitLayer.Dispose();
                portraitLayer=new Bitmap(w,h,PixelFormat.Format32bppPArgb);
                var pixels=portraitLayer.LockBits(new Rectangle(0,0,w,h),ImageLockMode.WriteOnly,PixelFormat.Format32bppPArgb);
                try{
                    using(var surface=SKSurface.Create(new SKImageInfo(w,h,SKColorType.Bgra8888,SKAlphaType.Premul),pixels.Scan0,pixels.Stride))
                    using(var img=SKImage.FromBitmap(expanded?fadedSkia:normalSkia)){
                        var canvas=surface.Canvas;
                        canvas.Clear(SKColors.Transparent);
                        canvas.Scale(scale);
                        canvas.DrawImage(img,SKRect.Create(center-mascotWidth/2,mascotY,mascotWidth,mascotWidth*317/360),
                            new SKSamplingOptions(SKCubicResampler.Mitchell),null);
                        canvas.Flush();
                    }
                }finally{portraitLayer.UnlockBits(pixels);}
                layerX=center;layerY=mascotY;layerW=mascotWidth;layerExpanded=expanded;
            }
            var state=g.Save();
            try{g.ResetTransform();g.DrawImageUnscaled(portraitLayer,PrimaryPixelLeft,0);}
            finally{g.Restore(state);}
            return true;
        }catch(Exception error){System.Diagnostics.Debug.WriteLine(error);skiaOff=true;DisposeSkia();return false;}
    }
    void DisposeSkia(){
        if(normalSkia!=null)normalSkia.Dispose();
        if(fadedSkia!=null)fadedSkia.Dispose();
        if(portraitLayer!=null)portraitLayer.Dispose();
        normalSkia=fadedSkia=null;portraitLayer=null;
    }
}
