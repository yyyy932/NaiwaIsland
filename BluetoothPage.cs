using System;
using System.Windows.Forms;
using System.Threading.Tasks;

sealed partial class NaiwaIsland {
    IslandPage btPanel;
    Label btTitle;
    ListBox devices;
    bool btBusy;
    void OpenBluetooth(){
        if(btPanel!=null&&!btPanel.IsDisposed){btPanel.Activate();return;}
        var f=btPanel=NewPage("蓝牙电量",228,ToolIcon.Bluetooth);
        btTitle=Caption(f,"已连接的蓝牙设备",17,14,292,34,true);
        ActionButton(f,"刷新",314,14,88,RefreshDevices);
        devices=Add(f,new QuietList{EmptyMessage="等待设备连接",HorizontalScrollbar=true,IntegralHeight=false,BackColor=secondary,ForeColor=foreground,BorderStyle=BorderStyle.None},17,61,386,100);
        Caption(f,"每分钟检查连接，电量以设备上报为准。",17,171,387,39);
        Present(f);RefreshDevices();
    }
    async void RefreshDevices(){
        if(btBusy)return;
        btBusy=true;
        var f=btPanel;
        btTitle.Text="正在检查蓝牙…";
        try{
            var result=await Task.Run(new Func<Task<string[]>>(ConnectedBatteries));
            if(f.IsDisposed)return;
            devices.Items.Clear();devices.Items.AddRange(result);UpdateExtent(devices);
            btTitle.Text=result.Length==0?"当前未检测到已连接的蓝牙设备":"已连接的蓝牙设备  ·  "+result.Length;
        }catch(Exception){if(!f.IsDisposed){btTitle.Text="无法读取蓝牙，请检查系统蓝牙开关";devices.Items.Clear();}}
        finally{btBusy=false;if(btPanel!=f&&btPanel!=null&&!btPanel.IsDisposed)RefreshDevices();}
    }
}
