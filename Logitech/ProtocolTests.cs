namespace Logitech;

static class ProtocolTests
{
    // Solaar tests/logitech_receiver/fake_hidpp.py r_keyboard_2 and
    // test_receiver.py receiver C52B (GPL-2.0-or-later). Payloads, not raw USB captures.
    sealed class Fixture:ILink
    {
        public byte[] Send(byte slot,byte command,byte function,params byte[] args)
        {
            if(slot==255&&command==0x83&&function==0xb5&&args[0]==0x20)
                return Convert.FromHexString("20200840820402020700000000000000");
            if(slot!=3)throw new IOException();
            if(command==0&&function>>4==0&&args.SequenceEqual(new byte[]{0,1}))return [1,0,1];
            if(command==1&&function>>4==0)return [8];
            if(command==1&&function>>4==1)return Convert.FromHexString(new[]{"00010001","00200003","00030001","01000003","1B040003","00070003","00050003","10000001"}[args[0]-1]);
            throw new IOException();
        }
        public void Dispose(){}
    }
    public static void Run(Action<bool> check)
    {
        var request=Frame.Encode(3,0,9,[0,1]);
        check(Convert.ToHexString(request)=="10030009000100");
        check(Frame.Encode(255,0,9,[0,1],true).Length==20);
        check(Frame.Encode(3,5,0x39,[0,1,0,0,2])[0]==17);
        check(Frame.Match(request,[16,3,0,9,1,0,1])!.SequenceEqual(new byte[]{1,0,1}));
        check(Frame.Match(request,[16,4,0,9,1,0,1])==null);
        check(Frame.Match(request,[17,3,0,9,1,0,1])==null);
        using var link=new Fixture();
        var table=new FeatureTable(link,3);
        table.Discover();
        check(table.Entries[0x1B04].Index==5&&table.Entries[0x1000].Index==8&&!table.Has(0x2201));
        check(new Registers(link,255).Paired(1,false)=="4082");
        check(Model.All.Length>=231 && Model.All.All(m=>Model.Lookup(m.Bus,m.Vid,m.Pid)==m));
        foreach(var m in Model.All){
            var packet=m.Bus=="RX"?Frame.Encode(255,0x83,0xB5,[(byte)(m.Kind=="bolt"?0x51:0x20)]):
                Frame.Encode((byte)(m.Bus=="WP"?1:m.Protocol=="1.0"?0:255),0,9,[0,1],m.Bus=="BT");
            if(packet.Length!=(m.Bus=="BT"?20:7))throw new IOException(m.Key);
        }
        check(Model.Lookup("RX","046D","C548")?.Slots==6);
    }
}
