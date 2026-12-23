namespace Logitech;
static class FeatureTests
{
    internal sealed class Fake(params ushort[] features):ILink
    {
        public readonly List<(ushort id,int fn,byte[] data)> Calls=[];
        public Func<ushort,int,byte[],byte[]> Reply=(id,fn,data)=>throw new Exception("Unexpected call");
        public byte[] Send(byte slot,byte command,byte function,params byte[] args){
            int fn=function>>4;
            if(command==0)return [1,0,1];
            if(command==1&&fn==0)return [(byte)(features.Length+1)];
            if(command==1)return [..Numbers.Big(args[0]==1?1:features[args[0]-2]),0,1];
            ushort id=features[command-2];
            Calls.Add((id,fn,args));
            return Reply(id,fn,args);
        }
        public FeatureTable Table(){var f=new FeatureTable(this,3);f.Discover();return f;}
        public void Dispose(){}
    }
    public static void Run(Action<bool> check)
    {
        using var link=new Fake(0x1004,0x2201,0x8060,0x2121,0x2111,0x1b04);
        link.Reply=(id,fn,args)=>(id,fn) switch{
            (0x1004,1)=>[84,4,1,0],
            (0x2201,1)=>[0,1,144,224,100,6,64,0,0],
            (0x2201,2)=>[0,3,32,3,32],
            (0x8060,0)=>[0x8b],
            (0x2121,1)=>[5],
            (0x1b04,0)=>[2],
            (0x1b04,1)=>[0,(byte)(195+args[0]),0,0,0,0,1,1,0],
            _=>[0,0,0]
        };
        var f=link.Table();
        check(Power.Read(f,new(link,3),Model.All[0]).Value==84);
        var dpi=Pointer.Dpi(f);check(dpi.Read()==800&&dpi.Allowed!(1500)&&!dpi.Allowed(1650));
        dpi.Set(1200);check(link.Calls.Last().data.SequenceEqual(new byte[]{0,4,176}));
        var rate=Pointer.Rate(f);check(rate.Allowed!(8)&&!rate.Allowed(3));
        var wheel=Wheel.Build(f).ToArray();
        wheel[0].Set(1);check(link.Calls.Last().data[0]==7);
        wheel[2].Set(32);check(link.Calls.Last().fn==2&&link.Calls.Last().data.SequenceEqual(new byte[]{0,32,0}));
        var key=Buttons.Build(f).First();key.Set(196);
        check(link.Calls.Last().data.SequenceEqual(new byte[]{0,195,0,0,196})&&!key.Allowed!(8));
        More(check);
        var profile=new Profile{DeviceValues=new(){["test"]=new(){["dpi"]=800}}};
        check(Store.Read(Store.Json(profile)).DeviceValues["test"]["dpi"]==800);
    }
    static void More(Action<bool> check)
    {
        using var link=new Fake(0x1982,0x40a2,0x8100,0x8070,0x8061);
        link.Reply=(id,fn,data)=>(id,fn) switch{
            (0x1982,0)=>[1,24,32,0,0,3,2,0,4,0,6,0],
            (0x1982,2)=>[6],
            (0x8100,0)=>[1,3,1,2,0,5,4,0,64,0],
            (0x8100,2)=>[1,0,0],
            (0x8100,4)=>[0,1,0],
            (0x8100,5)=>[0,(byte)(data[3]/4+1),1,0],
            (0x8070,0)=>[1,0,0,0,1],
            (0x8070,1)=>[0,0,1,2,0],
            (0x8070,2)=>[0,data[1],0,data[1]],
            (0x8070,14)=>[0,1,255,255,255,0,0,0,0,0,0,0],
            _=>[0,0,0]
        };
        var f=link.Table();f.Entries[0x1982]=new(2,0,3);
        var kb=Keyboard.Build(f).ToDictionary(k=>k.Key);
        kb["delay6"].Set(20);
        check(link.Calls.Last().data.SequenceEqual(new byte[]{1,24,255,3,4,0,4,0,6,0}));
        kb["fn"].Set(1);
        check(link.Calls.Last().fn==1&&link.Calls.Last().data[0]==1);
        var prof=Gaming.Profiles(f).Last();
        prof.Set(2);
        check(link.Calls.Last().data.SequenceEqual(new byte[]{0,2}));
        var zone=Gaming.Lights(f).Single();
        check(zone.Read()==0xffffff);
        zone.Set(0x102030);
        check(Convert.ToHexString(link.Calls.Last().data)=="000110203000000000000000");
        check(Gaming.Crc("123456789"u8)==0x29b1);
        check(Convert.ToHexString(Frame.Encode(255,0x80,0xb2,[1,0,30]))=="10FF80B201001E");
        check(Convert.ToHexString(Frame.Encode(255,0x82,0xc1,[3,2]))=="11FF82C103020000000000000000000000000000");
        check(!ReceiverOps.Manage(Model.Lookup("RX","046D","C52F")!));
    }
}
