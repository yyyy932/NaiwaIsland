using System;
using System.Drawing;
using System.Windows.Forms;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Windows.Media.Control;
using Windows.Media;
using Session=Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
sealed partial class NaiwaIsland {
    Session activeSession;
    long gapSince=-1, anchor;
    double position,trackLength,startSeconds,rate=1,seekRatio;
    bool seeking,canSeek;
    string lyricKey="",seekKey;
    List<KeyValuePair<double,string>> linesLrc=new List<KeyValuePair<double,string>>();
    Session PickAudio(){
        Session best=null;
        int score=-1;
        var current=mediaManager.GetCurrentSession();
        foreach(var s in mediaManager.GetSessions()){
            try{
                var info=s.GetPlaybackInfo();
                if(info.PlaybackType==MediaPlaybackType.Video)continue;
                int value=(info.PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing?8:0)
                    +(s.SourceAppUserModelId==playerId?2:0)+(s==current?1:0);
                if(value>score){best=s;score=value;}
            }catch(System.Runtime.InteropServices.COMException){}
        }
        return best;
    }
    bool KeepMusic(){
        if(!mediaAvailable)return false;
        long now=clock.ElapsedMilliseconds;
        if(gapSince<0)gapSince=now;
        nextMediaPoll=now+500;
        return now-gapSince<3000;
    }
    void UpdateTimeline(Session session,GlobalSystemMediaTransportControlsSessionPlaybackInfo info){
        try {
            var t=session.GetTimelineProperties();
            startSeconds=t.StartTime.TotalSeconds;
            trackLength=Math.Max(0,t.EndTime.TotalSeconds-startSeconds);
            rate=info.PlaybackRate??1;
            position=t.Position.TotalSeconds-startSeconds;
            var age=(DateTimeOffset.UtcNow-t.LastUpdatedTime).TotalSeconds;
            if(mediaPlaying&&age>0&&age<86400)position+=age*rate;
            anchor=clock.ElapsedMilliseconds;
            canSeek=trackLength>0 && info.Controls.IsPlaybackPositionEnabled;
        }catch(Exception){trackLength=0;canSeek=false;}
    }
    double ElapsedTrack(){
        if(seeking)return seekRatio*trackLength;
        return Math.Max(0,Math.Min(trackLength,position+(mediaPlaying?(clock.ElapsedMilliseconds-anchor)*rate/1000.0:0)));
    }
    bool StartSeek(int x,int y){
        if(!musicExpanded || trackLength<=0 || x<Px(12)||x>Px(342)||y<Px(69)||y>Px(92))return false;
        if(!canSeek){mediaMessage="此播放器不支持拖动";Invalidate();return true;}
        if(mediaBusy){mediaMessage="正在更新，请稍后拖动";Invalidate();return true;}
        seekKey=lyricKey; Capture=seeking=true;MoveSeek(x+PrimaryPixelLeft);return true;
    }
    void MoveSeek(int x){
        seekRatio=Math.Min(1,Math.Max(0,(double)(x-PrimaryPixelLeft-Px(18))/Px(318)));
        Invalidate();
    }
    async void EndSeek(){
        seeking=false;Capture=false;
        if(activeSession==null||mediaBusy||seekKey!=lyricKey)return;
        mediaBusy=true;
        try{
            double target=seekRatio*trackLength;
            if(await ReadMedia(activeSession.TryChangePlaybackPositionAsync(TimeSpan.FromSeconds(startSeconds+target).Ticks))){
                position=target;anchor=clock.ElapsedMilliseconds;nextMediaPoll=anchor+650;
            }else mediaMessage="播放器未接受跳转";
        }catch(Exception){mediaMessage="跳转失败";}
        finally{mediaBusy=false;if(!IsDisposed)Invalidate();}
    }
    static string Stamp(double n){return ((int)n/60)+":"+((int)n%60).ToString("00");}
    void PaintTimeline(Graphics g,string detail,Color ink){
        double elapsed=ElapsedTrack();
        string line=lyricsOn&&mediaMessage.Length==0?CurrentLine():"";
        using(var font=new Font("Microsoft YaHei UI",13,GraphicsUnit.Pixel))
        using(var brush=new SolidBrush(ink))
        using(var fmt=new StringFormat{FormatFlags=StringFormatFlags.NoWrap,Trimming=StringTrimming.EllipsisCharacter}){
            g.DrawString(line.Length>0?line:detail,font,brush,new RectangleF(17,trackLength>0?45:60,trackLength>0?220:317,24),fmt);
            if(trackLength<=0)return;
            fmt.Alignment=StringAlignment.Far;
            g.DrawString(Stamp(elapsed)+" / "+Stamp(trackLength),font,brush,new RectangleF(230,45,106,24),fmt);
            float x=18+318*(float)(elapsed/trackLength);
            Tile(g,18,78,318,5,2.5f,Color.FromArgb(64,ink),Color.Transparent);
            Tile(g,18,78,x-18,5,2.5f,Ink.Gold,Color.Transparent);
            if(canSeek)using(var head=new SolidBrush(Ink.Gold))g.FillEllipse(head,x-4,76,9,9);
        }
    }
    static List<KeyValuePair<double,string>> ParseLrc(string text){
        var result=new List<KeyValuePair<double,string>>();
        var offset=Regex.Match(text,@"(?i)\[offset:([+-]?\d+)\]");
        int ms;int.TryParse(offset.Groups[1].Value,out ms);
        var tags=new Regex(@"\[(\d{1,3}):([0-5]\d)(?:[.:](\d{1,3}))?\]");
        foreach(var row in text.Split('\n')){
            var content=tags.Replace(row,"").Trim();
            foreach(Match m in tags.Matches(row)){
                double time=int.Parse(m.Groups[1].Value)*60+int.Parse(m.Groups[2].Value)
                    +(int.Parse(m.Groups[3].Value.PadRight(3,'0'))-(double)ms)/1000;
                result.Add(new KeyValuePair<double,string>(time,content));
            }
        }
        return result.OrderBy(k=>k.Key).ToList();
    }
    string CurrentLine(){
        if(trackLength<=0||linesLrc.Count==0)return "";
        int lo=0,hi=linesLrc.Count;
        double at=ElapsedTrack();
        while(lo<hi){int mid=(lo+hi)/2;if(linesLrc[mid].Key<=at)lo=mid+1;else hi=mid;}
        return lo==0?"":linesLrc[lo-1].Value;
    }
    string LyricPath(string key){
        using(var h=System.Security.Cryptography.SHA256.Create())
            return Path.Combine(dataRoot,"Lyrics",BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(key)))+".lrc");
    }
    void LoadLyrics(){
        string key=artist+"\n"+song;
        if(key==lyricKey)return;
        lyricKey=key;linesLrc.Clear();
        try{var p=LyricPath(key);if(File.Exists(p))linesLrc=ParseLrc(File.ReadAllText(p));}catch(Exception){}
    }
    void ImportLyrics(){
        if(!mediaAvailable||activeSession==null){MessageBox.Show(this,"请先在播放器中播放歌曲。");return;}
        string key=lyricKey;
        using(var dialog=new OpenFileDialog{Filter="时间轴歌词 (*.lrc)|*.lrc",Title="导入当前歌曲的 UTF-8 歌词 · "+song}){
            if(dialog.ShowDialog(this)!=DialogResult.OK)return;
            try {
                if(new FileInfo(dialog.FileName).Length>512000)throw new Exception("歌词文件过大");
                string text=File.ReadAllText(dialog.FileName,new UTF8Encoding(false,true));
                if(ParseLrc(text).Count==0)throw new Exception("未找到有效时间戳");
                string p=LyricPath(key);
                Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,text);
                lyricKey="";LoadLyrics();Invalidate();
                MessageBox.Show(this,lyricsOn?"已绑定这首歌，随播放器时间轴显示。":"已导入，请在设置中心开启歌词。");
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"导入失败");}
        }
    }
}
