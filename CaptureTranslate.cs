using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Windows.Storage.Streams;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using PixelFormat=System.Drawing.Imaging.PixelFormat;


sealed partial class NaiwaIsland {
    bool capturing;
    IslandPage translation;
    TextBox originalText,translatedText;
    ComboBox sourceBox,targetBox;
    Button grab,translateNow,enhance;
    byte[] lastSelection;
    string recognitionNote;
    Label translationHint;
    int translationVersion;
    bool suppressLanguage,translating;
    static readonly string[] targetCodes={"zh","en","ja","ko","fr"};
    static readonly string[] sourceCodes={"auto","zh","en"};
    static readonly string languagePath=Path.Combine(dataRoot,"translation-language.txt");

    sealed class Selection:Form {
        readonly Bitmap frozen;
        Point anchor,mouse;
        bool moving;
        public Rectangle Area;
        public Selection(Bitmap image,Rectangle desktop){
            frozen=image;FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;AutoScaleMode=AutoScaleMode.None;
            ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;KeyPreview=true;
            Bounds=desktop;Cursor=Cursors.Cross;Text="奶娃框选翻译";
            BackColor=Color.Black;
        }
        protected override void OnShown(EventArgs e){base.OnShown(e);Activate();}
        protected override bool ProcessCmdKey(ref Message m,Keys key){
            if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
            return base.ProcessCmdKey(ref m,key);
        }
        protected override void OnMouseDown(MouseEventArgs e){
            if(e.Button==MouseButtons.Right){DialogResult=DialogResult.Cancel;return;}
            if(e.Button!=MouseButtons.Left)return;
            moving=true;Capture=true;anchor=mouse=e.Location;Area=Rectangle.Empty;Invalidate();
        }
        void Track(Point pt){
            mouse=pt;
            Area=Rectangle.Intersect(ClientRectangle,Rectangle.FromLTRB(Math.Min(anchor.X,pt.X),Math.Min(anchor.Y,pt.Y),
                Math.Max(anchor.X,pt.X),Math.Max(anchor.Y,pt.Y)));
            Invalidate();
        }
        protected override void OnMouseMove(MouseEventArgs e){
            if(moving)Track(e.Location);
        }
        protected override void OnMouseUp(MouseEventArgs e){
            if(!moving||e.Button!=MouseButtons.Left)return;
            moving=false;Track(e.Location);Capture=false;
            if(Area.Width>=6&&Area.Height>=6)DialogResult=DialogResult.OK;
            else{Area=Rectangle.Empty;Invalidate();}
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;g.DrawImageUnscaled(frozen,0,0);
            using(var dim=new SolidBrush(Color.FromArgb(102,0,0,0)))g.FillRectangle(dim,ClientRectangle);
            if(!Area.IsEmpty){
                g.DrawImage(frozen,Area,Area,GraphicsUnit.Pixel);
                using(var outline=new Pen(Color.FromArgb(255,219,139),2))g.DrawRectangle(outline,Area);
            }
            string tip=moving?Area.Width+" × "+Area.Height+"   松开识别":"拖动框选文字   ·   Esc 或右键取消";
            var screen=Screen.FromPoint(Cursor.Position).Bounds;
            var at=moving?new Point(mouse.X+14,mouse.Y+16):PointToClient(new Point(screen.Left+(screen.Width-300)/2,screen.Top+30));
            at.X=Math.Max(0,Math.Min(ClientSize.Width-310,at.X));at.Y=Math.Max(0,Math.Min(ClientSize.Height-48,at.Y));
            var box=new Rectangle(at.X,at.Y,300,40);
            using(var fill=new SolidBrush(Color.FromArgb(29,25,21)))g.FillRectangle(fill,box);
            using(var font=new Font("Microsoft YaHei UI",11))
                TextRenderer.DrawText(g,tip,font,box,Color.FromArgb(255,219,139),TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
        }
    }
    [DllImport("dwmapi.dll")]static extern int DwmFlush();
    async Task<Bitmap> SelectScreenText(){
        capturing=true;
        try{
            ShowWindow(Handle,0);
            if(notesWindow!=null&&!notesWindow.IsDisposed)ShowWindow(notesWindow.Handle,0);
            await Task.Delay(180);
            DwmFlush();
            var desktop=SystemInformation.VirtualScreen;
            using(var image=new Bitmap(desktop.Width,desktop.Height,PixelFormat.Format32bppRgb)){
                using(var g=Graphics.FromImage(image))g.CopyFromScreen(desktop.Left,desktop.Top,0,0,desktop.Size,CopyPixelOperation.SourceCopy);
                using(var overlay=new Selection(image,desktop)){
                    if(overlay.ShowDialog()!=DialogResult.OK)return null;
                    return image.Clone(overlay.Area,PixelFormat.Format32bppRgb);
                }
            }
        }finally{
            capturing=false;
            if(!IsDisposed){
                ShowWindow(Handle,4);
                if(notesWindow!=null&&!notesWindow.IsDisposed)ShowWindow(notesWindow.Handle,4);
                Activate();
            }
        }
    }
    static async Task<string> WindowsRecognize(Bitmap crop,string source){
        var langs=OcrEngine.AvailableRecognizerLanguages;
        var lang=langs.FirstOrDefault(x=>x.LanguageTag.StartsWith(source=="en"?"en":"zh",StringComparison.OrdinalIgnoreCase));
        var engine=lang==null?OcrEngine.TryCreateFromUserProfileLanguages():OcrEngine.TryCreateFromLanguage(lang);
        if(engine==null)throw new InvalidOperationException("系统未安装文字识别语言包。可直接粘贴原文。");
        double zoom=Math.Min(crop.Height<550?2.0:1.0,(double)OcrEngine.MaxImageDimension/Math.Max(crop.Width,crop.Height));
        int w=Math.Max(1,(int)(crop.Width*zoom)),h=Math.Max(1,(int)(crop.Height*zoom));
        byte[] bytes=new byte[w*h*4];
        using(var scaled=new Bitmap(w,h,PixelFormat.Format32bppArgb)){
            using(var g=Graphics.FromImage(scaled)){
                g.Clear(Color.White);
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(crop,new Rectangle(0,0,w,h),0,0,crop.Width,crop.Height,GraphicsUnit.Pixel);
            }
            var data=scaled.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try{Marshal.Copy(data.Scan0,bytes,0,bytes.Length);}finally{scaled.UnlockBits(data);}
        }
        Windows.Storage.Streams.IBuffer buffer;
        using(var writer=new DataWriter()){writer.WriteBytes(bytes);buffer=writer.DetachBuffer();}
        using(var pixels=SoftwareBitmap.CreateCopyFromBuffer(buffer,BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
            var op=engine.RecognizeAsync(pixels);
            var elapsed=Stopwatch.StartNew();
            while(op.Status==Windows.Foundation.AsyncStatus.Started){
                if(elapsed.ElapsedMilliseconds>20000){op.Cancel();throw new TimeoutException();}
                await Task.Delay(35);
            }
            var result=op.GetResults();
            var lines=result.Lines.Select(line=>Regex.Replace(line.Text.Trim(),@"(?<=[\u3400-\u9fff，。！？、：；])\s+(?=[\u3400-\u9fff，。！？、：；])",""));
            return String.Join(Environment.NewLine,lines).Trim();
        }
    }
    sealed class PhotoResult {
        public string Text {get;set;}
        public bool Enhanced {get;set;}
        public bool Uncertain {get;set;}
        public bool SystemOcr {get;set;}
    }
    static byte[] EncodeSelection(Bitmap crop){
        using(var stream=new MemoryStream()){
            crop.Save(stream,ImageFormat.Png);
            return stream.ToArray();
        }
    }
    static async Task<PhotoResult> ReadSelection(byte[] png,string source,bool enhanced,Process ready){
        try{
            string response=await RunLocalEngine(enhanced?"photo_ocr.py --enhance":"photo_ocr.py",png,30000,ready);
            var result=new JavaScriptSerializer().Deserialize<PhotoResult>(response);
            if(result!=null&&!String.IsNullOrWhiteSpace(result.Text)){
                result.Text=result.Text.Replace("\r\n","\n").Replace("\n",Environment.NewLine);
                return result;
            }
        }catch(Exception error){
            Debug.WriteLine("Photo OCR unavailable: "+error.GetType().Name);
        }
        using(var stream=new MemoryStream(png,false))
        using(var crop=new Bitmap(stream)){
            return new PhotoResult{Text=await WindowsRecognize(crop,source),SystemOcr=true};
        }
    }
    static Task<string> OfflineText(string input,string from,string to){
        var payload=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(new {text=input,source=from,target=to}));
        return RunLocalEngine("translate.py",payload,60000);
    }
    static Process StartEngine(string script){
        var root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"engine");
        var info=new ProcessStartInfo(Path.Combine(root,"python.exe"),"-I -B "+script){
            WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
            RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
        };
        if(!File.Exists(info.FileName))throw new FileNotFoundException();
        info.EnvironmentVariables["OMP_NUM_THREADS"]="3";
        info.EnvironmentVariables["OPENBLAS_NUM_THREADS"]="1";
        return Process.Start(info);
    }
    static void StopEngine(Process worker){
        if(worker==null)return;
        try{if(!worker.HasExited)worker.Kill();}
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
        finally{worker.Dispose();}
    }
    static async Task<string> RunLocalEngine(string script,byte[] payload,int timeout,Process ready=null){
        var worker=ready??StartEngine(script);
        try{
            var reply=worker.StandardOutput.ReadToEndAsync();var errors=worker.StandardError.ReadToEndAsync();
            var exit=Task.Run(()=>worker.WaitForExit(timeout));
            var write=worker.StandardInput.BaseStream.WriteAsync(payload,0,payload.Length);
            if(await Task.WhenAny(write,exit)==exit&&!exit.Result)throw new TimeoutException();
            await write;
            worker.StandardInput.Close();
            if(!await exit)throw new TimeoutException();
            string answer=await reply;await errors;
            if(worker.ExitCode!=0||String.IsNullOrWhiteSpace(answer))throw new IOException();
            return answer.Trim().Replace("\r\n","\n").Replace("\n",Environment.NewLine);
        }finally{StopEngine(worker);}
    }
    ComboBox LanguageBox(Control parent,string[] languages,int left,int wide,string label){
        var c=Add(parent,new LanguageChoice{ItemHeight=Px(24),DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Standard,AccessibleName=label,
            BackColor=secondary,ForeColor=foreground},left,18,wide,32);
        c.Items.AddRange(languages);c.SelectedIndex=0;return c;
    }
    void OpenTranslate(){
        if(translation!=null&&!translation.IsDisposed){translation.Activate();return;}
        var f=translation=NewPage("框选翻译",433,ToolIcon.Translate);
        sourceBox=LanguageBox(f,new[]{"自动识别","中文","英语"},17,118,"原文语言");
        Caption(f,"→",144,15,27,30,true);
        targetBox=LanguageBox(f,new[]{"简体中文","英语","日语","韩语","法语"},173,116,"翻译为");
        try{if(File.Exists(languagePath))targetBox.SelectedIndex=Math.Max(0,Array.IndexOf(targetCodes,File.ReadAllText(languagePath)));}catch(Exception){}
        grab=ActionButton(f,"框选屏幕",299,14,104,async delegate{await CaptureAndRead();});
        ((PillButton)grab).Primary=true;grab.ForeColor=background;
        Caption(f,"原文  ·  可编辑",17,59,157,31,true);
        enhance=ActionButton(f,"增强重识",186,56,117,async delegate{await CaptureAndRead(true);});
        enhance.Enabled=false;
        hints.SetToolTip(enhance,"重新处理上次选区，增强对比度和细节");
        originalText=Add(f,new TextBox{Multiline=true,ScrollBars=ScrollBars.None,MaxLength=6000,AccessibleName="原文"},17,96,385,98);
        translateNow=ActionButton(f,"翻译",313,56,89,async delegate{await TranslateInput();});
        Caption(f,"译文",17,205,225,32,true);
        ActionButton(f,"复制译文",295,201,107,delegate{
            if(translatedText.TextLength==0)return;
            try{Clipboard.SetText(translatedText.Text);translationHint.Text="译文已复制";}catch(ExternalException){translationHint.Text="剪贴板正忙，请重试";}
        });
        translatedText=Add(f,new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.None,AccessibleName="译文"},17,242,385,121);
        translationHint=Caption(f,"本机离线识别中英文照片或截图  ·  Esc 取消",17,373,386,46);translationHint.ForeColor=Ink.Sub;
        foreach(var field in new[]{originalText,translatedText}){
            field.TextChanged+=delegate(object sender,EventArgs args){
                var box=(TextBox)sender;
                if(box.IsDisposed)return;
                var dimensions=TextRenderer.MeasureText(box.Text,box.Font,new Size(Math.Max(1,box.Width-6),100000),TextFormatFlags.TextBoxControl|TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix);
                var needed=dimensions.Height>box.Height-3?ScrollBars.Vertical:ScrollBars.None;
                if(box.ScrollBars!=needed)box.ScrollBars=needed;
            };
        }
        originalText.TextChanged+=delegate{
            translationVersion++;translatedText.Clear();
            if(!suppressLanguage){
                lastSelection=null;recognitionNote=null;enhance.Enabled=false;
                translationHint.Text="点击翻译或更换目标语言";
            }
        };
        EventHandler changed=async delegate(object sender,EventArgs e){
            if(suppressLanguage||f.IsDisposed)return;
            if(sender==targetBox){
                try{SaveData(languagePath,targetCodes[targetBox.SelectedIndex]);}catch(Exception){}
            }
            if(originalText.TextLength>0)await TranslateInput();
        };
        sourceBox.SelectedIndexChanged+=changed;targetBox.SelectedIndexChanged+=changed;
        f.Disposed+=delegate{translationVersion++;lastSelection=null;recognitionNote=null;};
        Present(f);
    }
    void ToggleTranslation(bool busy){
        grab.Enabled=translateNow.Enabled=sourceBox.Enabled=targetBox.Enabled=!busy;
        enhance.Enabled=!busy&&lastSelection!=null;
        originalText.ReadOnly=busy;
    }
    async Task CaptureAndRead(bool retry=false){
        var f=translation;
        if(capturing||translating||(retry&&lastSelection==null))return;
        ToggleTranslation(true);
        Process pending=null;
        try{
            if(!retry){
                // Import native libraries during selection. No pixels are sent until mouse-up.
                try{pending=StartEngine("photo_ocr.py");}
                catch(IOException){}
                catch(System.ComponentModel.Win32Exception){}
                using(var image=await SelectScreenText()){
                    if(f.IsDisposed)return;
                    if(image==null){translationHint.Text="已取消框选";return;}
                    translationHint.Text="正在本机定位并识别文字…";
                    var bytes=await Task.Run(()=>EncodeSelection(image));
                    if(f.IsDisposed)return;
                    lastSelection=bytes;
                    suppressLanguage=true;
                    originalText.Clear();recognitionNote=null;
                    suppressLanguage=false;
                }
            }else translationHint.Text="正在增强对比度并重新识别…";
            var png=lastSelection;
            string src=sourceCodes[sourceBox.SelectedIndex];
            var ready=pending;
            pending=null; // RunLocalEngine owns this process from here on.
            var result=await Task.Run(()=>ReadSelection(png,src,retry,ready));
            if(f.IsDisposed)return;
            string value=result.Text;
            if(string.IsNullOrWhiteSpace(value)){translationHint.Text="未识别到文字，请贴近文字重新框选";return;}
            if(retry&&result.SystemOcr&&originalText.TextLength>0){
                translationHint.Text="增强识别未成功，已保留上次结果";return;
            }
            recognitionNote=result.SystemOcr?"Windows 备用识别":result.Enhanced?"增强识别":"本机识别";
            if(result.Uncertain)recognitionNote+="  ·  请核对原文";
            suppressLanguage=true;
            originalText.Text=value;
            if(src=="auto"){
                bool chinese=Regex.Matches(value,@"[\u3400-\u9fff]").Count*3>Regex.Matches(value,"[A-Za-z]").Count;
                if(chinese&&targetBox.SelectedIndex==0)targetBox.SelectedIndex=1;
                else if(!chinese&&targetBox.SelectedIndex==1)targetBox.SelectedIndex=0;
            }
            suppressLanguage=false;
            await TranslateInput();
        }catch(Exception){if(!f.IsDisposed)translationHint.Text="识别失败，请检查离线引擎或粘贴原文";}
        finally{StopEngine(pending);if(!f.IsDisposed){ToggleTranslation(false);suppressLanguage=false;}}
    }
    async Task TranslateInput(){
        var f=translation;
        var input=originalText.Text.Trim();
        if(input.Length==0||input.Length>6000){translationHint.Text="请输入 1 至 6000 字符，长文本请分段翻译";return;}
        int request=++translationVersion;
        translating=true;ToggleTranslation(true);translatedText.Clear();
        translationHint.Text="正在本机翻译…";
        try{
            var answer=await OfflineText(input,sourceCodes[sourceBox.SelectedIndex],targetCodes[targetBox.SelectedIndex]);
            if(f.IsDisposed||request!=translationVersion)return;
            translatedText.Text=answer;translationHint.Text="翻译完成  ·  "+(recognitionNote??"更换目标语言可重新翻译");
        }catch(FileNotFoundException){if(!f.IsDisposed)translationHint.Text="缺少离线引擎，请完整解压 engine 目录";}
        catch(TimeoutException){if(!f.IsDisposed)translationHint.Text="翻译超时，请缩小框选范围";}
        catch(Exception){if(!f.IsDisposed)translationHint.Text="翻译失败，请检查离线模型，或缩短文字后重试";}
        finally{translating=false;if(!f.IsDisposed)ToggleTranslation(false);}
    }
}
