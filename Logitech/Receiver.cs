namespace Logitech;
static class ReceiverOps
{
    public static bool Manage(Model m)=>m.Bus=="RX"&&m.Kind is "unifying" or "bolt" or "lightspeed"&&m.Sources.Any(s=>s.StartsWith("base_usb"));
    public static Dictionary<int,string> Slots(Model m,ILink link)
    {
        var regs=new Registers(link,255);
        var slots=new Dictionary<int,string>();
        for(int i=1;i<=m.Slots;i++){
            try{
                var id=regs.Paired(i,m.Kind=="bolt");
                if(id!=null)slots[i]=id;
            }catch(ProtocolFault e) when(e.Code is 2 or 3 or 8){}
        }
        if(slots.Count==0&&m.Kind is "nano" or "lenovo"){
            try{
                var data=regs.Read(0x2b5,4);
                if(data.Length>=5&&Numbers.Word(data,3) is not (0 or 65535))slots[1]=Convert.ToHexString(data,3,2);
            }catch(ProtocolFault){}
        }
        return slots;
    }
    public static Dictionary<int,string> Inspect(Device receiver)
    {
        using var link=receiver.Open();return Slots(receiver.Model,link);
    }
    static void Check(Device d){
        if(!Manage(d.Model)||d.Blocked())throw new IOException("Pairing unavailable or vendor software active");
    }
    static void Backup(Device d,Dictionary<int,string> slots,byte[]? flags=null)
    {
        Store.Save(Path.Combine(d.Folder,"Receiver",Guid.NewGuid()+".json"),Store.Json(new{slots,flags}));
    }
    public static string Unpair(Device d,int slot,string expected,Func<string,bool> confirm)
    {
        Check(d);
        if(slot<1||slot>d.Model.Slots)throw new IOException("Invalid slot");
        if(!confirm($"Remove {expected} from {d.Name} slot {slot}? It will stop working through this receiver. Reconnecting requires pairing again. Have another input device ready."))return "Cancelled";
        using var link=d.Open();
        var before=Slots(d.Model,link);
        if(before.GetValueOrDefault(slot)!=expected)throw new IOException("Pairing changed. Refresh first.");
        Backup(d,before);Check(d);
        new Registers(link,255).Write(d.Model.Kind=="bolt"?0x2c1:0xb2,3,(byte)slot);
        Thread.Sleep(500);
        if(Slots(d.Model,link).ContainsKey(slot))throw new IOException("Removal not verified");
        return $"Slot {slot} cleared";
    }
    public static string Pair(Device d,Func<string,bool> confirm,Action<string> inform)
    {
        Check(d);
        if(!confirm($"Open {d.Name} for pairing? A nearby compatible device in pairing mode can join this computer. Only put your intended device into pairing mode."))return "Cancelled";
        using var link=(HidLink)d.Open();
        var regs=new Registers(link,255);
        var before=Slots(d.Model,link);
        if(before.Count>=d.Model.Slots)throw new IOException("No free slots");
        var flags=regs.Read(0)[..3];
        Backup(d,before,flags);Check(d);
        bool change=(flags[1]&1)==0;
        try{
            if(change)regs.Write(0,flags[0],(byte)(flags[1]|1),flags[2]);
            Check(d);
            if(d.Model.Kind=="bolt"){
                if(!Bolt(d,link,regs,confirm,inform))return "Cancelled";
            }else{
                regs.Write(0xb2,1,0,30);
                inform("Pairing open for 30 seconds. Put the device into pairing mode.");
            }
            for(int i=0;i<30;i++){
                Thread.Sleep(1000);Check(d);
                var after=Slots(d.Model,link);
                foreach(var pair in after)
                    if(!before.ContainsKey(pair.Key))return $"Paired {pair.Value} in slot {pair.Key}";
            }
            throw new IOException("No new pairing verified");
        }finally{
            if(change)regs.Write(0,flags);
        }
    }
    static bool Bolt(Device device,HidLink link,Registers regs,Func<string,bool> confirm,Action<string> inform)
    {
        regs.Write(0xc0,30,1);
        inform("Hold the device pairing button. Waiting for Bolt discovery…");
        byte[]? identity=null;string? name=null;
        int counter=-1;
        var deadline=Environment.TickCount64+30000;
        while(identity==null||name==null){
            var evt=link.Next(Remaining(deadline));
            if(evt.Length<20||evt[2]!=0x4f)continue;
            int id=evt[3]|evt[4]<<8;
            if(counter==-1)counter=id;
            if(id!=counter)continue;
            if(evt[5]==0)identity=evt;
            if(evt[5]==1&&evt[6] is >0 and <=13)name=System.Text.Encoding.UTF8.GetString(evt,7,evt[6]);
        }
        Check(device);
        regs.Write(0xc0,30,2);
        if(!confirm($"Pair the discovered device “{name}”? Only accept if this is your device."))return false;
        Check(device);
        byte auth=identity[18];
        regs.Write(0x2c1,[1,0,..identity[10..16],auth,identity[7]==1?(byte)20:(byte)10]);
        deadline=Environment.TickCount64+30000;
        while(true){
            var evt=link.Next(Remaining(deadline));
            if(evt[2]==0x54&&evt[3]!=0){
                if(evt[3]==2&&evt[4]==0)return true;
                throw new IOException($"Bolt pairing failed ({evt[4]:X2})");
            }
            if(evt[2]!=0x4d||evt.Length<10)continue;
            var digits=System.Text.Encoding.ASCII.GetString(evt,4,6);
            if(!digits.All(char.IsAsciiDigit))throw new IOException("Invalid Bolt challenge");
            if((auth&1)!=0)inform("Type "+digits+" on the new keyboard and press Enter.");
            else inform(string.Join(" ",Convert.ToString(int.Parse(digits),2).PadLeft(10,'0').Select(bit=>bit=='1'?"R":"L"))+" then press both buttons.");
        }
    }
    static int Remaining(long end)=>end>Environment.TickCount64?(int)Math.Max(1,end-Environment.TickCount64):throw new IOException("Pairing timeout");
}
