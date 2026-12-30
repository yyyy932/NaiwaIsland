using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;

sealed partial class NaiwaIsland {
    [StructLayout(LayoutKind.Sequential)]struct DeviceNode {public int bytes; public Guid cls; public uint number; public IntPtr reserved;}
    [StructLayout(LayoutKind.Sequential)]struct PropKey {public Guid group; public uint id;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern IntPtr SetupDiGetClassDevs(IntPtr cls,string name,IntPtr owner,uint flags);
    [DllImport("setupapi.dll")]static extern bool SetupDiEnumDeviceInfo(IntPtr set,int index,ref DeviceNode node);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern bool SetupDiGetDeviceInstanceId(IntPtr set,ref DeviceNode n,StringBuilder text,int length,out uint used);
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode)]static extern bool SetupDiGetDeviceProperty(IntPtr set,ref DeviceNode n,ref PropKey key,out uint type,byte[] data,int length,out uint needed,uint flags);
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
    static string AddressOf(string id){
        var matches=Regex.Matches(id,@"(?i)(?:[a-f\d]{2}:){5}[a-f\d]{2}|(?<![a-f\d])[a-f\d]{12}(?![a-f\d])");
        return matches.Count==0?"":matches[matches.Count-1].Value.Replace(":","").ToUpperInvariant();
    }
    static Dictionary<string,int> PnpLevels(){
        var levels=new Dictionary<string,int>();
        var key=new PropKey{group=new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"),id=2};
        var set=SetupDiGetClassDevs(IntPtr.Zero,null,IntPtr.Zero,6);
        if(set==new IntPtr(-1))return levels;
        try{
            var node=new DeviceNode{bytes=Marshal.SizeOf(typeof(DeviceNode))};
            var buf=new StringBuilder(512);
            for(int index=0;SetupDiEnumDeviceInfo(set,index,ref node);index++){
                uint size,type;
                if(!SetupDiGetDeviceInstanceId(set,ref node,buf,buf.Capacity,out size))continue;
                if(!buf.ToString().StartsWith("BTH",StringComparison.OrdinalIgnoreCase))continue;
                var data=new byte[4];
                if(!SetupDiGetDeviceProperty(set,ref node,ref key,out type,data,4,out size,0)||type!=3||size!=1||data[0]>100)continue;
                var addr=AddressOf(buf.ToString());
                if(addr.Length==12)levels[addr]=data[0];
            }
        }finally{SetupDiDestroyDeviceInfoList(set);}
        return levels;
    }
    static async Task<int> GattLevel(string deviceId){
        try{
            using(var device=await ReadMedia(BluetoothLEDevice.FromIdAsync(deviceId))){
                if(device==null||device.ConnectionStatus!=BluetoothConnectionStatus.Connected)return -1;
                var services=await ReadMedia(device.GetGattServicesForUuidAsync(GattServiceUuids.Battery));
                if(services.Status!=GattCommunicationStatus.Success)return -1;
                try{
                    foreach(var service in services.Services){
                        var data=await ReadMedia(service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel));
                        if(data.Status!=GattCommunicationStatus.Success)continue;
                        foreach(var ch in data.Characteristics){
                            var r=await ReadMedia(ch.ReadValueAsync(BluetoothCacheMode.Uncached));
                            if(r.Status!=GattCommunicationStatus.Success||r.Value.Length<1)continue;
                            using(var reader=DataReader.FromBuffer(r.Value)){
                                int value=reader.ReadByte();if(value<=100)return value;
                            }
                        }
                    }
                }finally{foreach(var s in services.Services)s.Dispose();}
            }
        }catch(Exception){}
        return -1;
    }
    static async Task<string[]> ConnectedBatteries(){
        var levels=PnpLevels();
        var results=new Dictionary<string,string>();
        int success=0;
        foreach(bool le in new[]{false,true}){
            DeviceInformationCollection devices;
            try{
                var filter=le?BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected):
                    BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);
                devices=await ReadMedia(DeviceInformation.FindAllAsync(filter));success++;
            }catch(Exception){continue;}
            foreach(var device in devices){
                string addr=AddressOf(device.Id);
                string key=addr==""?device.Id:addr;
                int battery;
                if(!levels.TryGetValue(addr,out battery))battery=le&&device.Pairing.IsPaired?await GattLevel(device.Id):-1;
                if(results.ContainsKey(key)&&battery<0)continue;
                results[key]=(battery>=0?battery+"%":"未上报电量")+"    ·    "+(String.IsNullOrWhiteSpace(device.Name)?"蓝牙设备":device.Name);
            }
        }
        if(success==0)throw new InvalidOperationException();
        return results.Values.ToArray();
    }
}
