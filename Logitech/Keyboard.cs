using System.Buffers.Binary;
using System.Text;
namespace Logitech;
static class Keyboard
{
    public static IEnumerable<ControlSpec> Build(FeatureTable f)
    {
        const Features kb=Features.Keyboard;
        ushort id=new ushort[]{0x40a3,0x40a2,0x40a0}.FirstOrDefault(f.Has);
        if(id!=0&&(id!=0x40a3||f.Has(0x1815))){
            byte[] Host()=>id==0x40a3?[f.Call(0x1815,0)[3]]:[];
            int Get(){var host=Host();var r=f.Call(id,0,host);return r[host.Length]&1;}
            yield return new("fn","Fn inversion",kb,Get,Numbers.Bit,v=>f.Call(id,1,[..Host(),(byte)v]),Numbers.Toggle,"0 normal · 1 inverted");
        }
        if(f.Has(0x1981))yield return new("lighttime","Backlight timeout",kb,()=>f.Call(0x1981,0)[0],
            v=>v is 0 or 2 or 5 or 10 or 20 or 60 or 180,v=>f.Call(0x1981,1,(byte)v),Hint:"0 off · 2 adaptive · 5, 10, 20, 60, 180");
        if(f.Has(0x1982)&&f.Entries[0x1982].Version>=3){
            byte[] Read(){
                var a=f.Call(0x1982,0);
                if(a.Length<12)throw new IOException("Short backlight reply");
                return a;
            }
            void Set(int offset,int value){
                var b=Read();
                bool manual=((b[1]>>3)&3)==3;
                if(offset==5&&!manual)throw new IOException("Manual lighting mode required");
                if(offset==5)b[5]=(byte)value;
                else BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(offset),(ushort)(value/5));
                f.Call(0x1982,1,[b[0],(byte)(b[1]&31),255,manual?b[5]:(byte)0,..b[6..12]]);
            }
            int count=f.Call(0x1982,2)[0];
            if(count>1&&((Read()[1]>>3)&3)==3)
                yield return new("light","Backlight level",kb,()=>Read()[5],v=>v>=0&&v<count,v=>Set(5,v),Hint:$"0–{count-1}");
            foreach(int offset in new[]{6,8,10}){
                string label=offset switch{6=>"Hands away",8=>"Hands near",_=>"External power"};
                yield return new("delay"+offset,label,kb,()=>5*BinaryPrimitives.ReadUInt16LittleEndian(Read().AsSpan(offset)),
                    v=>v>=5&&v<=600&&v%5==0,v=>Set(offset,v),v=>v+" s","5–600 seconds in steps of 5");
            }
        }
    }
    public static IEnumerable<ControlSpec> Hosts(FeatureTable f)
    {
        var b=f.Call(0x1815,0);
        if(b.Length<4||b[2]>8)yield break;
        yield return new("currentHost","Easy-Switch host",Features.Keyboard,()=>b[3]+1);
        if((b[0]&1)==0)yield break;
        for(byte i=0;i<b[2];i++){
            var info=f.Call(0x1815,1,i);
            if(info.Length<6||info[4]>64)continue;
            var bytes=new List<byte>();
            for(byte pos=0;pos<info[4];pos+=14){
                var r=f.Call(0x1815,3,i,pos);
                bytes.AddRange(r.Skip(2).Take(Math.Min(14,info[4]-pos)));
            }
            string name=Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0');
            yield return new("host"+i,"Host "+(i+1),Features.Keyboard,()=>info[1],Format:v=>v==0?"Unused":name);
        }
    }
}
sealed partial class Device
{
    partial void Extra(FeatureTable f,Action<ControlSpec> add,Action<string,Action> attempt)
    {
        void Add(IEnumerable<ControlSpec> controls){foreach(var control in controls)add(control);}
        attempt("Keyboard",()=>Add(Keyboard.Build(f)));
        if(f.Has(0x1815))attempt("Hosts",()=>Add(Keyboard.Hosts(f)));
        if(f.Has(0x8100))attempt("Onboard",()=>Add(Gaming.Profiles(f,Folder)));
        if(f.Has(0x8070)||f.Has(0x8071))attempt("Lighting",()=>Add(Gaming.Lights(f)));
        if(f.Has(0x8061)&&!f.Has(0x8060)){
            attempt("Report rate",()=>{
                int flags=Numbers.Word(f.Call(0x8061,1));
                bool Valid(int v)=>v is >=0 and <=6&&(flags&(1<<v))!=0;
                add(new("rateEx","Report rate",Features.Polling,()=>f.Call(0x8061,2)[0],Valid,
                    v=>f.Call(0x8061,3,(byte)v),v=>(125<<v)+" Hz",
                    string.Join(", ",Enumerable.Range(0,7).Where(Valid).Select(v=>$"{v} = {125<<v} Hz"))));
            });
        }
    }
}
