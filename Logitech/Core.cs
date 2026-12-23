namespace Logitech;

// All controls are built from a freshly negotiated table. Profiles hold values,
// never function numbers, indices, reports or device paths.
sealed record ControlSpec(string Key,string Label,Features Family,Func<int> Read,
    Func<int,bool>? Allowed=null,Action<int>? Write=null,Func<int,string>? Format=null,string Hint="")
{
    public Reading Inspect()
    {
        int value=Read();
        return new(Format?.Invoke(value)??value.ToString(),value);
    }
    public bool Writable=>Allowed!=null&&Write!=null;
    public void Set(int value)
    {
        if(!Writable||!Allowed!(value))throw new IOException("Value outside device capabilities");
        Write!(value);
    }
}

static class Numbers
{
    public static int Word(byte[] b,int i=0)=>b.Length<i+2?throw new IOException("Short HID++ reply"):b[i]*256+b[i+1];
    public static byte[] Big(int value)=>[(byte)(value>>8),(byte)value];
    public static string Toggle(int n)=>n==1?"On":"Off";
    public static bool Bit(int n)=>n is 0 or 1;
}
static class Power
{
    public static Reading Read(FeatureTable? table,Registers registers,Model device)
    {
        if(table!=null){
            bool unified=table.Has(0x1004);
            var b=unified?table.Call(0x1004,1):table.Call(0x1000,0);
            string state=b[2] switch{0=>"Discharging",1=>"Charging",2=>"Almost full",3=>"Full",_=>"Unknown"};
            if(unified&&b[0]==0)return Approx(b[1],state);
            return Percent(b[0],state);
        }
        if(device.Registers.Contains("BATTERY_CHARGE")){
            var b=registers.Read(13);
            return Percent(b[0],(b[2]&240) switch{48=>"Discharging",80=>"Charging",144=>"Full",_=>"Unknown"});
        }
        var a=registers.Read(7);
        return Approx(a[0] switch{7=>8,5=>4,3=>2,1=>1,_=>0},(a[1]&35) switch{0=>"Discharging",33=>"Charging",34=>"Full",_=>"Unknown"});
    }
    static Reading Percent(int level,string state)=>level>100?throw new IOException("Battery level unavailable"):new($"{level}% · {state}",level);
    static Reading Approx(int mask,string state)=>new((mask switch{8=>"Full",4=>"Good",2=>"Low",1=>"Critical",_=>"Unknown"})+" · "+state,mask is 1 or 2?10:-1);
}
static class Pointer
{
    public static HashSet<int> Values(byte[] bytes)
    {
        var list=new HashSet<int>();int previous=0;
        for(int i=1;i+1<bytes.Length;i+=2){
            int n=Numbers.Word(bytes,i);if(n==0)break;
            if((n&0xe000)==0xe000){
                int step=n&8191,last=Numbers.Word(bytes,i+2);i+=2;
                if(previous==0||step==0||last<=previous||last>0xdfff)throw new IOException("Invalid DPI interval");
                for(int v=previous+step;v<=last;v+=step)list.Add(v);
                previous=last;
            }else{list.Add(n);previous=n;}
        }
        return list;
    }
    public static ControlSpec Dpi(FeatureTable f)
    {
        var list=Values(f.Call(0x2201,1,0,0,0));
        int Get(){
            var b=f.Call(0x2201,2,0);
            if(b[0]!=0)throw new IOException("Unexpected sensor");
            int n=Numbers.Word(b,1);return n==0?Numbers.Word(b,3):n;
        }
        return new("dpi","Sensor DPI",Features.Dpi,Get,list.Contains,
            v=>f.Call(0x2201,3,[0,..Numbers.Big(v)]),Hint:list.Count==0?"No choices":$"{list.Min()} to {list.Max()} · advertised values only");
    }
    public static ControlSpec Rate(FeatureTable f)
    {
        int flags=f.Call(0x8060,0)[0];
        bool Valid(int v)=>v is >=1 and <=8&&(flags&(1<<(v-1)))!=0;
        return new("rate","Report interval",Features.Polling,()=>f.Call(0x8060,1)[0],Valid,
            v=>f.Call(0x8060,2,(byte)v),v=>$"{v} ms",string.Join(", ",Enumerable.Range(1,8).Where(Valid))+" ms");
    }
}
static class Wheel
{
    public static IEnumerable<ControlSpec> Build(FeatureTable f)
    {
        if(f.Has(0x2121)){
            byte Current()=>f.Call(0x2121,1)[0];
            yield return new("hires","High-resolution wheel",Features.Scroll,()=>(Current()>>1)&1,Numbers.Bit,
                v=>f.Call(0x2121,2,(byte)((Current()&~2)|(v<<1))),Numbers.Toggle,"0 off · 1 on");
        }
        ushort id=f.Has(0x2111)?(ushort)0x2111:(ushort)0x2110;
        if(!f.Has(id))yield break;
        int get=id==0x2111?1:0;
        yield return new("ratchet","SmartShift mode",Features.Scroll,()=>f.Call(id,get)[0],
            v=>v is 1 or 2,v=>f.Call(id,get+1,(byte)v,0,0),v=>v==1?"Free spin":"Ratchet","1 free spin · 2 ratchet");
        yield return new("threshold","SmartShift threshold",Features.Scroll,()=>f.Call(id,get)[1],
            v=>v is >=1 and <=50 or 255,v=>f.Call(id,get+1,0,(byte)v,0),Hint:"1–50 · 255 always ratcheted");
    }
}
static class Buttons
{
    public static IEnumerable<ControlSpec> Build(FeatureTable f)
    {
        const ushort id=0x1b04;
        int count=f.Call(id,0)[0];
        if(count>64)throw new IOException("Unexpected key count");
        var keys=new Dictionary<int,(int group,int mask)>();
        for(byte i=0;i<count;i++){
            var b=f.Call(id,1,i);
            if(b.Length<9)throw new IOException("Truncated control record");
            keys.Add(Numbers.Word(b),(b[6],b[7]));
        }
        foreach(var (cid,info) in keys){
            if(info.mask==0)continue;
            var choices=keys.Where(k=>k.Value.group is >=1 and <=8&&(info.mask&(1<<(k.Value.group-1)))!=0)
                .Select(k=>k.Key).Append(cid).ToHashSet();
            int Get(){
                var b=f.Call(id,2,Numbers.Big(cid));
                if(Numbers.Word(b)!=cid)throw new IOException("Control changed");
                int mapped=Numbers.Word(b,3);return mapped==0?cid:mapped;
            }
            yield return new($"key{cid}",cid is 0xc3 or 0xd0?"Gesture button "+cid:"Button "+cid,Features.Buttons,Get,
                choices.Contains,v=>f.Call(id,3,[..Numbers.Big(cid),0,..Numbers.Big(v)]),
                v=>v==cid?"Default":$"Button {v}",string.Join(", ",choices));
        }
    }
}
