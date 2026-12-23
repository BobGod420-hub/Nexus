using System.Buffers.Binary;
namespace Logitech;
static class Gaming
{
    const ushort Onboard=0x8100;
    internal static ushort Crc(ReadOnlySpan<byte> data)
    {
        ushort crc=65535;
        foreach(byte b in data){
            crc^=(ushort)(b<<8);
            for(int i=0;i<8;i++)crc=(ushort)((crc<<1)^((crc&0x8000)!=0?0x1021:0));
        }
        return crc;
    }
    static byte[] Sector(FeatureTable f,int address,int size)
    {
        byte[] data=new byte[size];
        for(int i=0;i<size;i+=16){
            int pos=Math.Min(i,size-16);
            var block=f.Call(Onboard,5,[..Numbers.Big(address),..Numbers.Big(pos)]);
            if(block.Length!=16)throw new IOException("Incomplete profile sector");
            block.CopyTo(data,pos);
        }
        if(Crc(data.AsSpan(0,size-2))!=Numbers.Word(data,size-2))throw new IOException("Profile checksum mismatch");
        return data;
    }
    static void UpdateStage(FeatureTable f,int sector,int offset,int dpi,int size,string folder)
    {
        var bytes=Sector(f,sector,size);
        if(Numbers.Word(f.Call(Onboard,4))!=sector)throw new IOException("Active profile changed");
        Store.Save(Path.Combine(folder,"Sectors",Guid.NewGuid()+".json"),Store.Json(new{sector,bytes}));
        if(Conflicts.Active())throw new IOException("Logitech software active");
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset),checked((ushort)dpi));
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(size-2),Crc(bytes.AsSpan(0,size-2)));
        f.Call(Onboard,6,[..Numbers.Big(sector),0,0,..Numbers.Big(size)]);
        for(int i=0;i<size;i+=16)f.Call(Onboard,7,bytes[i..Math.Min(size,i+16)]);
        f.Call(Onboard,8);
        if(!Sector(f,sector,size).SequenceEqual(bytes))throw new IOException("Profile sector verification failed");
    }
    public static IEnumerable<ControlSpec> Profiles(FeatureTable f,string folder="")
    {
        var info=f.Call(Onboard,0);
        if(info.Length<10||info[0]!=1||info[2]!=1||info[1] is <1 or >5||info[3] is 0 or >16)yield break;
        yield return new("mode","Onboard mode",Features.Profiles,()=>f.Call(Onboard,2)[0],Format:v=>v==1?"Onboard":"Host");
        if(f.Call(Onboard,2)[0]!=1)yield break;
        int Current()=>Numbers.Word(f.Call(Onboard,4));
        int active=Current();
        var valid=new HashSet<int>();
        for(int i=0;i<info[3];i++){
            var entry=f.Call(Onboard,5,0,0,0,(byte)(4*i));
            if(Numbers.Word(entry)==i+1&&entry[2]==1&&i+1<info[6])valid.Add(i+1);
        }
        if(!valid.Contains(active))yield break;
        yield return new("profile","Active onboard profile",Features.Profiles,Current,valid.Contains,
            v=>f.Call(Onboard,3,Numbers.Big(v)),Hint:string.Join(", ",valid));
        int size=Numbers.Word(info,7);
        if(size is not (255 or 256))yield break;
        var bytes=Sector(f,active,size);
        var available=f.Has(0x2201)?Pointer.Values(f.Call(0x2201,1,0,0,0)):[];
        var stages=new List<int>();
        for(int i=0;i<5;i++){
            int offset=3+2*i;
            int value=BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
            if(value is 0 or 65535)continue;
            stages.Add(i);
            int Read()=>BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset));
            yield return new($"sector{active}.{i}",$"P{active} · DPI {i+1}",Features.Profiles,Read,
                available.Contains,available.Contains(value)&&folder!=""?v=>{UpdateStage(f,active,offset,v,size,folder);bytes=Sector(f,active,size);}:null,Hint:"Advertised DPI values · changes onboard memory");
        }
        yield return new("stage","Active DPI stage",Features.Dpi,()=>f.Call(Onboard,11)[0]+1,
            v=>stages.Contains(v-1)&&Current()==active,v=>f.Call(Onboard,12,(byte)(v-1)),Hint:string.Join(", ",stages.Select(i=>i+1)));
    }
    public static IEnumerable<ControlSpec> Lights(FeatureTable f)
    {
        bool rgb=!f.Has(0x8070);
        ushort id=rgb?(ushort)0x8071:(ushort)0x8070;
        var info=rgb?f.Call(id,0,255,255,0):f.Call(id,0);
        int count=info[rgb?2:0];
        if(count>16)throw new IOException("Unexpected LED count");
        for(byte i=0;i<count;i++){
            byte zone=i;
            var z=f.Call(id,rgb?0:1,zone,255,0);
            if(z.Length<5||z[0]!=zone)continue;
            var modes=new Dictionary<int,int>();
            int n=z[rgb?4:3];if(n>32)continue;
            for(byte j=0;j<n;j++){
                var e=f.Call(id,rgb?0:2,zone,j,0);
                if(e[0]==zone&&e[1]==j)modes[j]=Numbers.Word(e,2);
            }
            string label="LED zone "+(zone+1);
            if(rgb||info.Length<5||(info[4]&1)==0){
                yield return new("zone"+zone,label,Features.Lighting,()=>n,Format:v=>v+" effects · no readback");continue;
            }
            // Persist only reversible, fully represented effects. Refuse to replace an
            // unknown mode, non-default ramp or undocumented parameter bytes.
            int Read(){
                var a=f.Call(id,14,zone);
                if(a.Length<12||a[0]!=zone||!modes.TryGetValue(a[1],out int mode)||a.Skip(5).Take(7).Any(x=>x!=0))return -2;
                return mode switch{0 when a[2]+a[3]+a[4]==0=>-1,1=>a[2]<<16|a[3]<<8|a[4],_=>-2};
            }
            bool Allowed(int v)=>v==-1?modes.ContainsValue(0):v is >=0 and <=0xffffff&&modes.ContainsValue(1);
            void Write(int value){
                var data=new byte[12];data[0]=zone;data[1]=(byte)modes.First(p=>p.Value==(value==-1?0:1)).Key;
                if(value>=0){data[2]=(byte)(value>>16);data[3]=(byte)(value>>8);data[4]=(byte)value;}
                f.Call(id,3,data);
            }
            yield return new("zone"+zone,label,Features.Lighting,Read,Allowed,Write,
                v=>v switch{-2=>"Other effect · read only",-1=>"Off",_=>$"#{v:X6}"},"#RRGGBB for static · -1 off");
        }
    }
}
