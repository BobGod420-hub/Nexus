using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Logitech;
static class Conflicts
{
    static readonly string[] Names=["logioptionsplus","logioptionsplus_agent","logioptionsplus_appbroker","LogiOptionsMgr","lghub","lghub_agent","lghub_updater","logi_lamparray_service.AMD64"];
    public static bool Active()
    {
        foreach(string name in Names){
            var processes=Process.GetProcessesByName(name);
            foreach(var p in processes)p.Dispose();
            if(processes.Length!=0)return true;
        }
        return false;
    }
}

sealed partial class Device : IDevice
{
    public Model Model {get;}
    public Endpoint[] Paths {get;}
    public byte Slot {get;}
    public Model? Receiver {get;}
    public string Name=>Model.Name;
    public string Vendor=>"Logitech";
    public string Key {get;}
    public Features Capabilities {get;private set;}
    public IReadOnlyList<Effect> Effects=>[];
    public Dictionary<string,ControlSpec> Controls {get;}=[];
    public Dictionary<string,Reading> Values {get;}=[];
    public IEnumerable<string> Settings=>Controls.Keys;
    public bool HasChanges(Profile p)=>p.DeviceValues.ContainsKey(Key);
    public bool Blocked()=>Conflicts.Active();
    public Endpoint? Find(Endpoint[] endpoints)=>endpoints.FirstOrDefault(e=>Paths.Any(p=>p.Path==e.Path));
    public Device(Model model,Endpoint[] paths,byte? slot=null,Model? receiver=null)
    {
        Model=model; Paths=paths; Slot=slot??(model.Protocol=="1.0"?(byte)0:(byte)255);Receiver=receiver;
        var hash=SHA256.HashData(Encoding.UTF8.GetBytes(paths[0].Path));
        Key=$"{model.Key}-{Convert.ToHexString(hash,0,8)}-{Slot}";
    }
    public string Folder=>Path.Combine(Store.Root,"Backups","Logitech",Key);
    public ILink Open()
    {
        if(Blocked())throw new IOException("Logitech software active. Access paused.");
        if(!Model.CanProbe)throw new IOException("Detection only • no documented HID++ route");
        var link=new HidLink(Paths);
        try{
            if(Receiver!=null&&new Registers(link,255).Paired(Slot,Receiver.Kind=="bolt")!=Model.Pid)
                throw new IOException("Receiver slot changed. Refresh first.");
            return link;
        }catch{link.Dispose();throw;}
    }
    public Reading Battery()
    {
        using var link=Open();
        var table=Discover(link);
        return Power.Read(table,new Registers(link,Slot),Model);
    }
    FeatureTable? Discover(ILink link)
    {
        if(Model.Protocol=="1.0")return null;
        var f=new FeatureTable(link,Slot);
        try{f.Discover();return f;}
        catch(ProtocolFault e) when(e.Code==1&&Model.Protocol==""){return null;}
    }
    public string Run(Endpoint endpoint,Profile profile,string operation,Action<string,Reading>? report=null)
    {
        using var link=Open();
        return Transfer(link,profile,operation,report);
    }
    internal string Transfer(ILink link,Profile p,string op,Action<string,Reading>? report=null)
    {
        var table=Discover(link);
        var regs=new Registers(link,Slot);
        var notices=new List<string>();
        Controls.Clear();Values.Clear();Capabilities=0;
        void Add(ControlSpec spec){Controls.Add(spec.Key,spec);Capabilities|=spec.Family;}
        void Try(string label,Action build){
            try{build();}catch(Exception e){notices.Add(label+" • "+e.Message);}
        }
        if(table==null||table.Has(0x1004)||table.Has(0x1000)){
            Try("Battery",()=>{
                Values["battery"]=Power.Read(table,regs,Model);
                Capabilities|=Features.Battery;
            });
        }
        if(table!=null){
            if(table.Has(0x2201))Try("DPI",()=>Add(Pointer.Dpi(table)));
            if(table.Has(0x8060))Try("Rate",()=>Add(Pointer.Rate(table)));
            foreach(var wheel in Wheel.Build(table))Add(wheel);
            if(table.Has(0x1b04))Try("Buttons",()=>{foreach(var key in Buttons.Build(table))Add(key);});
            Extra(table,Add,Try);
        }
        var wanted=op=="Restore"?Original():p.DeviceValues.GetValueOrDefault(Key)??new();
        var errors=new List<string>();var successes=new List<string>();
        if(op=="Read"){
            foreach(var spec in Controls.Values)Try(spec.Label,()=>Values[spec.Key]=spec.Inspect());
        }else{
            foreach(var (key,value) in wanted){
                try{
                    if(key.StartsWith("sector",StringComparison.Ordinal)&&op is not ("Manual" or "Restore"))
                        throw new IOException("Onboard memory edits require manual confirmation");
                    if(!Controls.TryGetValue(key,out var spec)||!spec.Writable||!spec.Allowed!(value))
                        throw new IOException("Unavailable or outside advertised choices");
                    var old=spec.Inspect();Values[key]=old;
                    if(!spec.Allowed(old.Value))throw new IOException("Cannot restore current value");
                    if(old.Value!=value){
                        Store.Save(Path.Combine(Folder,$"{DateTime.UtcNow:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json"),
                            Store.Json(new Dictionary<string,int>{{key,old.Value}}));
                        if(Blocked())throw new IOException("Logitech software active");
                        if(Receiver!=null&&regsForReceiver().Paired(Slot,Receiver.Kind=="bolt")!=Model.Pid)throw new IOException("Slot changed");
                        spec.Set(value);Values[key]=spec.Inspect();
                        if(Values[key].Value!=value)throw new IOException($"Requested {value}, read {Values[key].Text}");
                    }
                    successes.Add($"Verified {spec.Label} {Values[key].Text}");
                }catch(Exception e){errors.Add(key+" • "+e.Message);}
            }
        }
        foreach(var item in Values)report?.Invoke(item.Key,item.Value);
        if(errors.Count!=0)throw new ApplyException(errors,successes);
        return string.Join(Environment.NewLine,successes.Concat(notices).DefaultIfEmpty(op=="Read"?$"Read {Values.Count} settings":"No settings"));
        Registers regsForReceiver()=>new(link,255);
    }
    Dictionary<string,int> Original()
    {
        var original=new Dictionary<string,int>();
        foreach(var file in Directory.GetFiles(Folder,"*.json").Order())
            foreach(var pair in JsonSerializer.Deserialize<Dictionary<string,int>>(File.ReadAllText(file))!)original.TryAdd(pair.Key,pair.Value);
        return original;
    }
    partial void Extra(FeatureTable f,Action<ControlSpec> add,Action<string,Action> attempt);
}
