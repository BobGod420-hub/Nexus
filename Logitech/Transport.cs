using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Logitech;

record Model(string Bus,string Vid,string Pid,string Name,string Protocol,string Registers,int Slots,string Kind,int Interface,string[] Sources,string[] Features)
{
    public string Key=>Bus+"-"+Vid+"-"+Pid;
    public static readonly Model[] All=JsonSerializer.Deserialize<Model[]>(typeof(Model).Assembly.GetManifestResourceStream("Nexus.Catalog")!)!;
    public static Model? Lookup(string bus,string vid,string pid)=>All.FirstOrDefault(m=>m.Bus==bus&&m.Vid==vid&&m.Pid==pid);
    public bool CanProbe=>Protocol!="CENTURION" && Protocol!="Centurion" && Pid!="0B39" && Sources.Length>0;
    public static IEnumerable<(Model model,Endpoint[] paths)> Detect(Endpoint[] endpoints)
    {
        foreach(var group in endpoints.Where(e=>e.Vendor is 0x046D or 0x17EF).GroupBy(e=>Regex.Replace(Regex.Replace(e.Path,@"&col[\da-f]{2}",""),@"&[\da-f]{4}#\{.*$","")))
        {
            var e=group.First();
            string pid=e.Product.ToString("X4"),vid=e.Vendor.ToString("X4");
            var model=Lookup("RX",vid,pid)??Lookup(e.Bluetooth?"BT":"USB",vid,pid);
            if(model==null && e.Vendor!=0x046D)continue;
            model??=new(e.Bluetooth?"BT":"USB",vid,pid,pid=="0B39"?"G321 LIGHTSPEED":"Logitech "+pid,"","",0,"",-1,[],[]);
            var sorted=group.OrderBy(e=>e.Path,StringComparer.Ordinal).ToArray();
            if(model.Interface>=0&&e.Path.Contains("&mi_")&&!e.Path.Contains($"&mi_{model.Interface:x2}"))continue;
            yield return (model,sorted);
        }
    }
}

interface ILink:IDisposable
{
    byte[] Send(byte slot,byte command,byte function,params byte[] args);
}

sealed class ProtocolFault(string message,byte code):IOException(message)
{
    public byte Code=>code;
}
static class Frame
{
    public static byte[] Encode(byte slot,byte command,byte function,ReadOnlySpan<byte> payload,bool forceLong=false)
    {
        if(payload.Length>16)throw new ArgumentOutOfRangeException(nameof(payload));
        bool extended=forceLong||payload.Length>3||command==0x82;
        var packet=new byte[extended?20:7];
        packet[0]=(byte)(extended?17:16); packet[1]=slot;packet[2]=command;packet[3]=function;
        payload.CopyTo(packet.AsSpan(4));return packet;
    }
    public static byte[]? Match(byte[] request,ReadOnlySpan<byte> response)
    {
        if(response.Length<7||response[0] is not (16 or 17)||response[1]!=request[1])return null;
        int n=response[0]==16?7:20;
        if(response.Length<n)return null;
        if(response[2] is 0x8f or 0xff && response[3]==request[2]&&response[4]==request[3])
            throw new ProtocolFault($"HID++ {request[2]:X2}/{request[3]:X2} error {response[5]:X2}",response[5]);
        if(response[2]!=request[2]||response[3]!=request[3])return null;
        if(request[2]==0x83&&request[3]==0xb5&&response[4]!=request[4])return null;
        return response[4..n].ToArray();
    }
}

// One session per physical device. Only vendor collections can be opened.
sealed class HidLink:ILink
{
    readonly List<(FileStream Stream,int In,int Out)> pipes=[];
    public HidLink(IEnumerable<Endpoint> paths)
    {
        try{
            foreach(var e in paths.Where(p=>p.UsagePage>=0xff00&&p.Input is 7 or 20&&p.Output is 7 or 20))
                pipes.Add((new FileStream(e.Path,FileMode.Open,FileAccess.ReadWrite,FileShare.ReadWrite,1,FileOptions.Asynchronous),e.Input,e.Output));
            if(pipes.Count==0)throw new IOException("No Windows HID++ vendor collection");
        }catch{Dispose();throw;}
    }
    public byte[] Send(byte slot,byte command,byte function,params byte[] args)
    {
        var request=Frame.Encode(slot,command,function,args,!pipes.Any(p=>p.Out==7));
        var target=pipes.FirstOrDefault(p=>p.Out==request.Length);
        if(target.Stream==null)throw new IOException("Missing HID++ report channel");
        return Exchange(target.Stream,request).GetAwaiter().GetResult();
    }
    async Task<byte[]> Exchange(FileStream stream,byte[] request)
    {
        using var limit=new CancellationTokenSource(900);
        var tasks=pipes.Select(p=>Receive(p.Stream,p.In,request,limit.Token)).ToArray();
        try{
            await stream.WriteAsync(request,limit.Token).ConfigureAwait(false);
            return await (await Task.WhenAny(tasks).ConfigureAwait(false)).ConfigureAwait(false);
        }catch(OperationCanceledException){throw new IOException("HID++ timeout. Wake or reconnect the device.");}
        finally{
            limit.Cancel();
            try{await Task.WhenAll(tasks).ConfigureAwait(false);}catch{ /* Losing reads are cancelled. */ }
        }
    }
    readonly System.Collections.Concurrent.ConcurrentQueue<byte[]> events=new();
    public byte[] Next(int timeout)
    {
        if(events.TryDequeue(out var item))return item;
        using var limit=new CancellationTokenSource(timeout);
        var tasks=pipes.Select(p=>Receive(p.Stream,p.In,[],limit.Token)).ToArray();
        try{return Task.WhenAny(tasks).GetAwaiter().GetResult().GetAwaiter().GetResult();}
        catch(OperationCanceledException){throw new IOException("Pairing timed out. Check the slot list.");}
        finally{limit.Cancel();try{Task.WhenAll(tasks).GetAwaiter().GetResult();}catch{}}
    }
    async Task<byte[]> Receive(FileStream stream,int size,byte[] request,CancellationToken cancel)
    {
        var bytes=new byte[size];
        while(true){
            int n=await stream.ReadAsync(bytes,cancel).ConfigureAwait(false);
            if(n==0)throw new EndOfStreamException();
            if(n>=7 && bytes[1]==255 && bytes[2] is 0x4f or 0x4d or 0x54){
                if(request.Length==0)return bytes[..n];
                if(events.Count<32)events.Enqueue(bytes[..n]);
            }
            if(request.Length==0)continue;
            if(Frame.Match(request,bytes.AsSpan(0,n)) is byte[] data)return data;
        }
    }
    public void Dispose(){foreach(var p in pipes)p.Stream.Dispose();}
}

sealed class Registers(ILink link,byte slot)
{
    public byte[] Read(int reg, params byte[] args)=>link.Send(slot,(byte)(0x81|((reg>>8)&2)),(byte)reg,args);
    public byte[] Write(int reg, params byte[] args)=>link.Send(slot,(byte)(0x80|((reg>>8)&2)),(byte)reg,args);
    public string? Paired(int n,bool bolt)
    {
        if(n is <1 or >6)throw new ArgumentOutOfRangeException(nameof(n));
        byte sub=(byte)((bolt?0x50:0x1f)+n);
        var data=Read(0x2b5,sub);
        if(data.Length<8||data[0]!=sub)throw new IOException("Malformed pairing information");
        string id=bolt?$"{data[3]:X2}{data[2]:X2}":Convert.ToHexString(data,3,2);
        return id is "0000" or "FFFF"?null:id;
    }
}

record Feature(byte Index,byte Flags,byte Version);
sealed class FeatureTable(ILink link,byte slot)
{
    public readonly Dictionary<ushort,Feature> Entries=[];
    byte software=8;
    byte[] Request(byte index,int fn,params byte[] args)
    {
        if(fn is <0 or >15)throw new ArgumentException();
        software=(byte)(8+((software+1)&7));
        return link.Send(slot,index,(byte)((fn<<4)|software),args);
    }
    public void Discover()
    {
        Entries.Clear();
        var root=Request(0,0,0,1);
        if(root.Length<3||root[0] is 0 or >=128)throw new IOException("No HID++ feature set");
        var count=Request(root[0],0)[0];
        if(count<root[0]||count>=128)throw new IOException("Invalid feature count");
        var table=new Dictionary<ushort,Feature>();
        for(byte i=1;i<=count;i++){
            var entry=Request(root[0],1,i);
            if(entry.Length<3)throw new IOException("Truncated feature entry");
            var id=BinaryPrimitives.ReadUInt16BigEndian(entry);
            if(id==0||!table.TryAdd(id,new(i,entry[2],entry.Length>3?entry[3]:(byte)0)))throw new IOException("Invalid HID++ table");
        }
        if(!table.TryGetValue(1,out var set)||set.Index!=root[0])throw new IOException("Feature set changed");
        foreach(var item in table)Entries.Add(item.Key,item.Value);
    }
    public bool Has(ushort id)=>Entries.TryGetValue(id,out var f)&&(f.Flags&0xe0)==0;
    public byte[] Call(ushort id,int fn,params byte[] data)
    {
        if(!Has(id))throw new IOException($"Feature {id:X4} unavailable");
        return Request(Entries[id].Index,fn,data);
    }
}
