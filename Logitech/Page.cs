using Logitech;
using Peripheral=Logitech.Device;
partial class Dashboard
{
    readonly List<Peripheral> logi=[];
    readonly Dictionary<string,Dictionary<int,string>> slots=[];
    readonly HashSet<string> alerted=[];
    string signature="";
    int selectedDevice,firstDevice,firstSetting;
    bool logiPaused;
    DateTime nextPower;
    void ScanLogitech((Model model,Endpoint[] paths)[] found,bool paused)
    {
        string key=string.Join("|",found.Select(x=>x.paths[0].Path).Order());
        if(signature==key&&paused==logiPaused){
            if(!paused&&pending==0&&DateTime.UtcNow>=nextPower){
                nextPower=DateTime.UtcNow.AddSeconds(60);
                foreach(var d in logi.Where(x=>x.Capabilities.HasFlag(Features.Battery)).ToArray())ReadPower(d);
            }
            return;
        }
        signature=key;logiPaused=paused;logi.Clear();slots.Clear();
        selectedDevice=firstDevice=firstSetting=0;
        nextPower=DateTime.UtcNow.AddSeconds(60);
        foreach(var (model,paths) in found){
            Peripheral d=new(model,paths);logi.Add(d);
            if(!paused&&model.CanProbe)RefreshLogitech(d);
        }
        Invalidate();
    }
    void PowerNotice(Peripheral d)
    {
        if(!d.Values.TryGetValue("battery",out var power))return;
        if(power.Value is >=0 and <=15&&!power.Text.Contains("Charging")){
            if(alerted.Add(d.Key))tray.ShowBalloonTip(5000,"Low battery",d.Name+" · "+power.Text,ToolTipIcon.Warning);
        }else alerted.Remove(d.Key);
    }
    async void ReadPower(Peripheral d)
    {
        await io.WaitAsync();
        try{
            if(!logi.Contains(d)||logiPaused)return;
            var power=await Task.Run(d.Battery);
            if(!IsDisposed&&logi.Contains(d)){d.Values["battery"]=power;PowerNotice(d);Invalidate();}
        }catch(Exception){d.Values.Remove("battery");}
        finally{io.Release();}
    }
    bool ConfirmLogi(string question)=>(bool)Invoke(()=>MessageBox.Show(this,question,"Nexus · receiver",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes);
    void PairNotice(string text)=>Invoke(()=>{status=text;running["receiver"]=text;Invalidate();});
    async void RefreshLogitech(Peripheral d,string op="Read",Profile? profile=null,int slot=0)
    {
        if(logiPaused||!d.Model.CanProbe)return;
        var target=profile??new Profile();
        bool pairing=op is "Pair" or "Unpair";
        string job=pairing?"receiver":Guid.NewGuid().ToString();
        running[job]=d.Name+" · "+op+" pending…";pending++;Invalidate();
        await io.WaitAsync();
        try{
            if(!logi.Contains(d)||logiPaused)return;
            if(d.Model.Bus=="RX"){
                string message="";
                if(pairing){
                    if(op=="Pair")message=await Task.Run(()=>ReceiverOps.Pair(d,ConfirmLogi,PairNotice));
                    else{
                        string expected=slots[d.Key][slot];
                        message=await Task.Run(()=>ReceiverOps.Unpair(d,slot,expected,ConfirmLogi));
                    }
                }
                var list=await Task.Run(()=>ReceiverOps.Inspect(d));
                if(!logi.Contains(d))return;
                slots[d.Key]=list;
                logi.RemoveAll(x=>x.Receiver==d.Model&&x.Paths==d.Paths);
                foreach(var (position,pid) in list){
                    var model=Model.Lookup("WP","046D",pid)??new Model("WP","046D",pid,"Paired "+pid,"","",0,"",-1,[],[]);
                    Peripheral child=new(model,d.Paths,(byte)position,d.Model);
                    logi.Add(child);if(model.CanProbe)RefreshLogitech(child);
                }
                Notice(message==""?$"{d.Name} · {list.Count} paired":message);
            }else{
                var next=new Peripheral(d.Model,d.Paths,d.Slot,d.Receiver);
                IDevice plugin=next;
                string result;
                try{
                    result=await Task.Run(()=>plugin.Run(d.Paths[0],target,op));
                }finally{
                    int index=logi.IndexOf(d);
                    if(index>=0&&next.Values.Count>0){logi[index]=next;PowerNotice(next);}
                }
                foreach(var line in result.Split(Environment.NewLine))history.Insert(0,d.Name+" · "+line);
                Notice(d.Name+" · "+result.Split(Environment.NewLine)[0]);
            }
        }catch(Exception e){
            if(e is ApplyException failed)foreach(var step in failed.Steps)history.Insert(0,d.Name+" · "+step);
            Notice(d.Name+" · "+e.Message,true,()=>{var current=logi.Find(x=>x.Key==d.Key);if(current!=null)RefreshLogitech(current);});
        }finally{io.Release();pending--;running.Remove(job);Invalidate();}
    }
    void ApplyLogitech()
    {
        if(logiPaused)return;
        foreach(var d in logi.Where(x=>x.HasChanges(p)&&x.Model.Bus!="RX").ToArray())RefreshLogitech(d,"Apply",Clone(p));
    }
    void EditLogi(Peripheral d,ControlSpec spec,Reading old)
    {
        if(pending>0||logiPaused)return;
        string? text=Ask(spec.Label+" · "+spec.Hint,old.Value.ToString());
        if(text==null)return;
        int value=text.StartsWith('#')&&spec.Family==Features.Lighting&&text.Length==7?Convert.ToInt32(text[1..],16):int.Parse(text);
        if(!spec.Allowed!(value))throw new IOException("Value outside supported choices. "+spec.Hint);
        bool memory=spec.Key.StartsWith("sector");
        if(memory&&!ConfirmLogi("Rewrite this onboard profile’s DPI stage? Do not disconnect the device during the operation."))return;
        if(!memory){
            if(!p.DeviceValues.TryGetValue(d.Key,out var settings))p.DeviceValues[d.Key]=settings=new();
            settings[spec.Key]=value;dirty=true;
        }
        var target=new Profile();target.DeviceValues[d.Key]=new(){{spec.Key,value}};
        RefreshLogitech(d,"Manual",target);
    }
    void LogitechPage()
    {
        if(logi.Count==0){
            Box(280,185,908,480,card,16,edge);
            T("No Logitech devices detected",320,320,24,ink,true);
            T("Connect a USB device or receiver, or connect Bluetooth in Windows.",320,375,16,muted);
            T("Nexus checks for changes automatically.",320,407,15,muted);
            return;
        }
        selectedDevice=Math.Clamp(selectedDevice,0,logi.Count-1);
        firstDevice=Math.Clamp(firstDevice,0,Math.Max(0,logi.Count-5));
        for(int i=firstDevice;i<Math.Min(logi.Count,firstDevice+5);i++){
            int n=i,y=185+(i-firstDevice)*85;
            var item=logi[n];bool selected=selectedDevice==n;
            Box(280,y,276,76,selected?tint:card,12,selected?mint:edge);
            T(item.Name,294,y+8,15,ink,true,246);
            T((item.Receiver==null?item.Model.Bus:"Slot "+item.Slot)+"  ·  "+item.Model.Pid+"   /   Tier "+(item.Model.CanProbe?2:3),294,y+39,14,muted);
            Hit(280,y,276,76,()=>{selectedDevice=n;firstSetting=0;});
        }
        if(logi.Count>5){
            Btn("Previous",280,621,128,()=>firstDevice=Math.Max(0,firstDevice-5));
            Btn("More",420,621,136,()=>firstDevice+=5);
        }
        var d=logi[selectedDevice];
        Box(572,185,616,480,card,16,edge);
        T(d.Name,594,202,20,ink,true,430);
        T($"{d.Model.Vid}:{d.Model.Pid}    /    "+(d.Model.CanProbe?"Tier 2 · unverified hardware":"Tier 3 · detection only"),594,243,14,muted);
        if(!d.Model.CanProbe||logiPaused){
            T(!d.Model.CanProbe?"No validated HID++ path for this device.":"Waiting for Logitech software to close.",595,337,17,ink,true,560);
            T("No commands sent. Windows macros are available in Macro studio.",595,386,15,muted,false,530,false,55);
            return;
        }
        if(pending==0)Btn("Refresh",1059,203,106,()=>RefreshLogitech(d));
        if(d.Model.Bus=="RX"){
            if(!slots.TryGetValue(d.Key,out var list)){T("Waiting for receiver inventory",595,305);return;}
            for(int i=1;i<=d.Model.Slots;i++){
                int pos=i,y=286+(i-1)*52;
                T("Slot "+pos,596,y,15,muted);
                bool present=list.TryGetValue(pos,out var id);
                T(present?Model.Lookup("WP","046D",id!)?.Name??id!:"No pairing reported",676,y,15,ink,true,350);
                if(present&&pending==0&&ReceiverOps.Manage(d.Model))Btn("Unpair",1050,y-4,106,()=>RefreshLogitech(d,"Unpair",slot:pos));
            }
            if(pending==0&&ReceiverOps.Manage(d.Model)&&list.Count<d.Model.Slots)Btn("Pair device",596,607,174,()=>RefreshLogitech(d,"Pair"),true);
            return;
        }
        var values=d.Values.ToArray();
        firstSetting=Math.Clamp(firstSetting,0,Math.Max(0,values.Length-6));
        for(int i=firstSetting;i<Math.Min(values.Length,firstSetting+6);i++){
            var (key,value)=values[i];int y=282+(i-firstSetting)*51;
            d.Controls.TryGetValue(key,out var spec);
            T(spec?.Label??"Battery",595,y,15,ink,true,240);
            T(value.Text,830,y,14,mint,false,225);
            Line(596,y+38,1164,y+38,edge);
            if(pending==0&&spec!=null&&spec.Writable&&spec.Allowed!(value.Value))
                Btn("Edit",1070,y-4,90,()=>EditLogi(d,spec,value));
        }
        if(values.Length==0)T(pending>0?"Discovering advertised features…":"No readable controls. See Activity.",596,320);
        if(values.Length>6){
            Btn("Previous",594,609,107,()=>firstSetting=Math.Max(0,firstSetting-6));
            Btn("More",712,609,92,()=>firstSetting+=6);
        }
        if(pending==0&&Directory.Exists(d.Folder))Btn("Restore originals",991,609,172,()=>{
            if(ConfirmLogi("Restore backed-up settings for "+d.Name+"? This can change onboard settings."))RefreshLogitech(d,"Restore");
        });
    }
}
