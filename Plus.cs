using System;
using System.Drawing;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics.Eventing.Reader;

sealed partial class NaiwaIsland {
    static string dataRoot { get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"NaiwaIsland");} }
    static readonly string config=Path.Combine(dataRoot,"plus.ini");
    volatile bool audioOn;
    bool clipOn, eco=true, lyricsOn=true, watching;
    long lastQuery=-1000;
    int emptyReads;
    EventLogWatcher watcher;
    [DllImport("user32.dll",EntryPoint="SendMessageW")] static extern IntPtr Redraw(IntPtr w,int msg,IntPtr a,IntPtr b);
    [DllImport("user32.dll")] static extern bool AddClipboardFormatListener(IntPtr w);
    [DllImport("user32.dll")] static extern bool RemoveClipboardFormatListener(IntPtr w);
    bool TryOriginalWindow(IslandNotice item) {
        uint pid;
        if(item.SourceWindow==IntPtr.Zero || GetWindowThreadProcessId(item.SourceWindow,out pid)==0 ||
            pid!=item.SourcePid || ChatAppFromWindow(item.SourceWindow)!=item.App) return false;
        ShowWindow(item.SourceWindow,9);
        return SetForegroundWindow(item.SourceWindow);
    }
    void WakeNotices() {
        nextNoticePoll=Math.Min(nextNoticePoll, Math.Max(lastQuery+750,clock.ElapsedMilliseconds+180));
    }
    void StartPlus() {
        StartDesk();
        if(clipOn) clipOn=AddClipboardFormatListener(Handle);
        try {
            var query=new EventLogQuery("Microsoft-Windows-PushNotification-Platform/Operational",PathType.LogName,
                "*[System[(EventID=3052 or EventID=3054 or EventID=3055 or EventID=3056 or EventID=3153)]]");
            watcher=new EventLogWatcher(query);
            watcher.EventRecordWritten+=delegate(object sender,EventRecordWrittenEventArgs e) {
                if(e.EventRecord!=null) e.EventRecord.Dispose();
                bool failed=e.EventException!=null;
                try {BeginInvoke(new Action(delegate {if(failed) watching=false; WakeNotices();}));}
                catch(InvalidOperationException){}
            };
            watcher.Enabled=true; watching=true;
        } catch(Exception){watching=false;}
    }
    void StopPlus(){
        pulse.Dispose();if(aiWatcher!=null)aiWatcher.Dispose();
        if(watcher!=null){watcher.Dispose();watcher=null;}
        if(clipOn && IsHandleCreated) RemoveClipboardFormatListener(Handle);
        clips.Clear();
    }
    void SetupPlus(){
        if(testOutput!=null)return;
        try {
            var opts=File.ReadAllLines(config);
            audioOn=opts.Contains("audio");clipOn=opts.Contains("clipboard");
            eco=!opts.Contains("fast");lyricsOn=!opts.Contains("noLyrics");
        } catch(IOException){} catch(UnauthorizedAccessException){}
        FormClosing+=delegate(object sender,FormClosingEventArgs e){
            if(e.CloseReason==CloseReason.UserClosing && notesWindow!=null && !notesWindow.IsDisposed && !notesWindow.ConfirmExit())e.Cancel=true;
        };
        AttachDrop(this);
        menu.Items.Add("文件置物架",null,delegate{OpenDrawer(false);});
        menu.Items.Add("剪贴板历史",null,delegate{OpenDrawer(true);});
        menu.Items.Add("为当前歌曲导入 LRC",null,delegate{ImportLyrics();});
        menu.Items.Add("日程清单",null,delegate{OpenTodos();});
        menu.Items.Add("框选翻译",null,delegate{OpenTranslate();});
        menu.Items.Add("AI 额度",null,delegate{OpenAi();});
        menu.Items.Add("蓝牙电量",null,delegate{OpenBluetooth();});
        menu.Items.Add("设置中心",null,delegate{Settings();});
    }
    IslandPage settings,drawer;
    T Add<T>(Control f,T c,int x,int y,int w,int h) where T:Control{
        c.Bounds=new Rectangle(Px(x),Px(y),Px(w),Px(h));
        if(c is TextBox){
            c.BackColor=secondary;c.ForeColor=foreground;
            var text=(TextBox)(Control)c;
            text.BorderStyle=BorderStyle.None;
            c.SetBounds(Px(x+8),Px(y+(text.Multiline?6:5)),Px(w-16),Px(h-11));
        }
        if(c is NumericUpDown){
            c.BackColor=secondary;c.ForeColor=foreground;
            ((NumericUpDown)(Control)c).BorderStyle=BorderStyle.None;
            c.SetBounds(Px(x+8),Px(y+5),Px(w-16),Px(h-10));
        }
        if(c is ListBox)c.SetBounds(Px(x+4),Px(y+4),Px(w-8),Px(h-8));
        if(c is ListBox||c is TextBox||c is NumericUpDown){
            c.GotFocus+=delegate{f.Invalidate();};c.LostFocus+=delegate{if(!f.IsDisposed)f.Invalidate();};
        }
        f.Controls.Add(c);
        var list=c as ListBox;
        if(list!=null)StyleList(list);
        return c;
    }
    Button ActionButton(Control f,string title,int x,int y,int w,Action action){
        var b=(PillButton)MakeButton(title,x,y,w,34,delegate{action();},f);
        b.AccessibleName=title;
        if(title=="保存"||title=="新增"||title=="确定"||title=="添加"||title=="翻译"){b.Primary=true;b.ForeColor=background;}
        return b;
    }
    void SelectPill(Button tab,bool active){((PillButton)tab).Primary=active;tab.ForeColor=active?background:foreground;tab.Invalidate();}
    void Settings(){
        if(settings!=null&&!settings.IsDisposed){settings.Activate();return;}
        var f=settings=NewPage("设置中心",466,ToolIcon.Settings);
        Add(f,new Label{Text="常规",ForeColor=accent},20,16,350,25);
        var a=Add(f,new IslandToggle{Text="待机时降低刷新频率",Checked=eco},20,47,380,30);
        var b=Add(f,new IslandToggle{Text="显示本地同步歌词",Checked=lyricsOn},20,84,380,30);
        var c=Add(f,new IslandToggle{Text="辅助检测聊天提示音",Checked=audioOn},20,121,380,30);
        var d=Add(f,new IslandToggle{Text="记录最近 30 条剪贴板文本",Checked=clipOn},20,158,385,30);
        Caption(f,"可能包含敏感信息，关闭记录或退出即清空。",20,192,380,27).ForeColor=Ink.Sub;
        Caption(f,"AI 额度",20,227,380,26,true);
        Caption(f,watching?"通知 · 事件唤醒":"通知 · 定期查询",20,349,174,30).ForeColor=Ink.Sub;
        Caption(f,skiaOff?"绘图 · GDI+ 兼容模式":"绘图 · SkiaSharp",204,349,196,30).ForeColor=Ink.Sub;
        var aiToggle=Add(f,new IslandToggle{Text="读取本机可用的 AI 额度",Checked=aiRead},20,256,380,30);
        var alertToggle=Add(f,new IslandToggle{Text="Codex 任务完成时提醒",Checked=aiAlert,Enabled=aiRead},20,293,380,30);
        aiToggle.CheckedChanged+=delegate{alertToggle.Enabled=aiToggle.Checked;};
        ActionButton(f,"通知权限",20,405,116,async delegate{await RequestNoticeAccess();});
        ActionButton(f,"取消",180,405,100,f.Close);
        ActionButton(f,"保存",292,405,108,delegate{
            if(d.Checked&&!clipOn&&!AddClipboardFormatListener(Handle)){MessageBox.Show(f,"无法监听剪贴板");return;}
            try{
                Directory.CreateDirectory(dataRoot);
                if(aiToggle.Checked!=aiRead||alertToggle.Checked!=aiAlert)SetAiOptions(aiToggle.Checked,alertToggle.Checked);
                File.WriteAllLines(config,new[]{a.Checked?"":"fast",b.Checked?"":"noLyrics",c.Checked?"audio":"",d.Checked?"clipboard":""});
            }catch(Exception ex){if(d.Checked&&!clipOn)RemoveClipboardFormatListener(Handle);MessageBox.Show(f,ex.Message);return;}
            if(!d.Checked){RemoveClipboardFormatListener(Handle);clips.Clear();}
            eco=a.Checked;lyricsOn=b.Checked;audioOn=c.Checked;clipOn=d.Checked;
            RefreshDrawer();Invalidate();f.Close();
        });
        Present(f,page==drawer&&drawer!=null);
    }
    readonly List<string> clips=new List<string>(), files=new List<string>();
    ListBox entries;
    Label status;
    bool clipPage;
    void CaptureClip(){
        try {
            var data=Clipboard.GetDataObject();
            if(data==null||data.GetDataPresent("ExcludeClipboardContentFromMonitorProcessing")||
                data.GetDataPresent("CanIncludeInClipboardHistory")||!data.GetDataPresent(DataFormats.UnicodeText))return;
            var value=data.GetData(DataFormats.UnicodeText) as string;
            RememberClip(value);
        }catch(Exception error){System.Diagnostics.Debug.WriteLine(error.Message);}
    }
    void RememberClip(string value){
        if(string.IsNullOrWhiteSpace(value)||value.Length>65536)return;
        clips.Remove(value); clips.Insert(0,value);if(clips.Count>30)clips.RemoveAt(30);
        if(clipPage)RefreshDrawer();
    }
    void AttachDrop(Control target){
        target.AllowDrop=true;
        target.DragEnter+=delegate(object s,DragEventArgs e){
            e.Effect=e.Data.GetDataPresent(DataFormats.FileDrop)?e.AllowedEffect&DragDropEffects.Copy:DragDropEffects.None;
        };
        target.DragDrop+=delegate(object s,DragEventArgs e){
            var paths=e.Data.GetData(DataFormats.FileDrop) as string[];
            if(paths==null)return;
            AddPaths(paths); OpenDrawer(false);
        };
    }
    void AddPaths(string[] paths){
        foreach(var p in paths)if(!files.Contains(p,StringComparer.OrdinalIgnoreCase)&&files.Count<200)files.Add(p);
    }
    void RefreshDrawer(){
        if(entries==null||entries.IsDisposed)return;
        entries.BeginUpdate();entries.Items.Clear();
        foreach(var s in clipPage?clips:files) entries.Items.Add(clipPage?s.Substring(0,Math.Min(180,s.Length)).Replace("\n"," ").Replace("\r"," "):s);
        UpdateExtent(entries);entries.EndUpdate();
        status.Text=clipPage?(clipOn?"双击复制，或插入当前笔记光标处":"请在设置中心开启文本记录"):"拖入暂存，按 Ctrl 多选后拖出 · 移除不删原件";
    }
    string[] SelectedEntries(){
        return entries.SelectedIndices.Cast<int>().Select(i=>(clipPage?clips:files)[i]).ToArray();
    }
    void CopySelected(){
        var values=SelectedEntries();if(values.Length==0)return;
        try{
            if(clipPage)Clipboard.SetText(string.Join(Environment.NewLine,values));
            else {var list=new System.Collections.Specialized.StringCollection();list.AddRange(values);Clipboard.SetFileDropList(list);}
            status.Text="已复制";
        }catch(ExternalException){status.Text="剪贴板忙，请重试";}
    }
    void OpenDrawer(bool clip){
        if(drawer!=null&&!drawer.IsDisposed&&clipPage==clip){RefreshDrawer();drawer.Activate();return;}
        clipPage=clip;
        if(drawer!=null&&!drawer.IsDisposed)drawer.Close();
        var f=drawer=NewPage(clip?"剪贴板历史":"文件置物架",352,clip?ToolIcon.Clipboard:ToolIcon.Files);
        SelectPill(ActionButton(f,"置物架",16,14,104,delegate{OpenDrawer(false);}),!clip);
        SelectPill(ActionButton(f,"剪贴板",128,14,104,delegate{OpenDrawer(true);}),clip);
        ActionButton(f,"设置",322,14,82,Settings);
        entries=Add(f,new QuietList{EmptyMessage=clip?"暂无复制记录":"将文件拖到这里",BackColor=secondary,ForeColor=foreground,BorderStyle=BorderStyle.None,
            IntegralHeight=false,HorizontalScrollbar=true,SelectionMode=SelectionMode.MultiExtended},16,65,388,182);
        status=Add(f,new Label(),16,258,392,29);
        ActionButton(f,"复制",16,298,80,CopySelected);
        ActionButton(f,clip?"插入笔记":"拖出所选",104,298,104,delegate{
            if(clip){var values=SelectedEntries();if(values.Length>0&&notesWindow!=null){f.Close();notesWindow.InsertClip(string.Join(Environment.NewLine,values));}}
            else DragFiles();
        });
        ActionButton(f,"移除",216,298,90,delegate{foreach(var v in SelectedEntries())(clip?clips:files).Remove(v);RefreshDrawer();});
        ActionButton(f,"清空",314,298,90,delegate{(clip?clips:files).Clear();RefreshDrawer();});
        entries.DoubleClick+=delegate{CopySelected();};
        if(!clip){
            AttachDrop(f);AttachDrop(entries);
            Rectangle zone=Rectangle.Empty;
            entries.MouseDown+=delegate(object s,MouseEventArgs e){
                if(e.Button!=MouseButtons.Left||entries.IndexFromPoint(e.Location)<0)return;
                zone=new Rectangle(e.X-4,e.Y-4,8,8);
            };
            entries.MouseMove+=delegate(object s,MouseEventArgs e){
                if(e.Button==MouseButtons.Left&&!zone.IsEmpty&&!zone.Contains(e.Location)){zone=Rectangle.Empty;DragFiles();}
            };
            entries.MouseUp+=delegate{zone=Rectangle.Empty;};
        }
        RefreshDrawer();Present(f);
    }
    void DragFiles(){
        var paths=SelectedEntries().Where(p=>File.Exists(p)||Directory.Exists(p)).ToArray();
        if(paths.Length==0){status.Text="请先选择仍然存在的文件";return;}
        entries.DoDragDrop(new DataObject(DataFormats.FileDrop,paths),DragDropEffects.Copy);
    }
}
