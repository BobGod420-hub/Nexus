"""Extract facts from the pinned Solaar checkout without importing or executing it."""
import ast, json, re
from pathlib import Path
src=Path(".ref/solaar")
lib=src/"lib/logitech_receiver"
rows={}
aliases=[]
def add(bus,pid,name,source,proto="",registers="",slots=0,kind="",features=(),vid="046D",interface=-1):
    pid=pid.upper()
    assert re.fullmatch("[0-9A-F]{4}",pid),pid
    k=(bus,vid,pid)
    row=rows.setdefault(k,dict(Bus=bus,Vid=vid,Pid=pid,Name=name,Protocol="",Registers="",Slots=slots,Kind=kind,Interface=interface,Sources=[],Features=[]))
    if name.lower() not in row["Name"].lower().split(" / ") and name.lower() not in row["Name"].lower():
        row["Name"]+=" / "+name
    if proto and not row["Protocol"]:row["Protocol"]=str(proto)
    if registers:row["Registers"]=registers
    if source not in row["Sources"]:row["Sources"].append(source)
    row["Features"]=sorted(set(row["Features"])|set(features))

for call in ast.walk(ast.parse((lib/"descriptors.py").read_text(encoding="utf8"))):
    if not isinstance(call,ast.Call) or getattr(call.func,"id","")!="_D":continue
    kw={a.arg:a.value for a in call.keywords}
    def val(k,default=None):return ast.literal_eval(kw[k]) if k in kw else default
    name=ast.literal_eval(call.args[0]) or val("codename") or "Unnamed"
    ids=val("wpid",())
    pairs=[("WP",p) for p in (ids if isinstance(ids,tuple) else [ids])]
    for k,bus in [("usbid","USB"),("btid","BT")]:
        if val(k):pairs.append((bus,f"{val(k):04X}"))
    source="descriptors.py#L"+str(call.lineno)
    if not pairs:aliases.append([name,source])
    for bus,pid in pairs:
        add(bus,pid,name,source,val("protocol"),",".join(re.findall(r"Reg\.(\w+)",ast.unparse(kw["registers"]))) if "registers" in kw else "",interface=val("interface",-1) if bus=="USB" else -1)
for n,line in enumerate((lib/"base_usb.py").read_text().splitlines(),1):
    m=re.search(r"= _(\w+?)_receiver(\w*)\(0x(\w+)\)",line)
    if m:
        kind,extra,pid=m.groups()
        add("RX",pid,kind.title()+" receiver","base_usb.py#L"+str(n),slots=6 if kind in ["bolt","unifying"] else 4 if kind=="ex100" else 2 if pid in ("C534","C537") else 1,kind=kind,vid="17EF" if kind=="lenovo" else "046D",interface=2 if kind in ["bolt","unifying","lightspeed"] else 1)
for n,line in enumerate((src/"docs/devices.md").read_text(encoding="utf8").splitlines(),1):
    if not line.startswith("|"):continue
    name,pid,proto=[v.strip() for v in line.strip("|").split("|")][:3]
    ref="devices.md#L"+str(n)
    if re.fullmatch("[0-9a-f]{4}:[0-9a-f]{4}",name):
        add("RX",name[5:],pid+" receiver",ref,slots=int(proto),kind=pid.lower(),vid=name[:4].upper())
    elif re.fullmatch("[0-9A-Fa-f]{4}",pid):add("WP",pid,name,ref,proto)
    elif not pid:aliases.append([name,ref])
for f in sorted((src/"docs/devices").glob("*")):
    if f.name=="00README.txt":continue
    s=f.read_text(encoding="utf8",errors="replace")
    name=re.sub(r" [0-9A-Fa-f]{4}$","",f.stem)
    def find(pattern):
        m=re.search(pattern,s,re.I|re.M)
        return m.group(1).upper() if m else ""
    pid=find(r"^\s*(?:WPID|Wireless PID)\s*:\s*([\dA-F]{4})") or find(r"^\s*USB id\s*:\s*046d:([\dA-F]{4})")
    if not pid:pid={"mk700":"2008","performance-mx":"101A"}.get(f.stem,f.stem[-4:])
    proto=find(r"^\s*Protocol\s*:\s*HID\+\+ ([\d.]+)")
    if "Centurion" in s and not proto:proto="Centurion"
    features=re.findall(r"^\s*\d+:\s+.*?\{([A-F0-9]{4})\}",s,re.M)
    bus="RX" if ("RX","046D",pid) in rows else "BT" if pid.startswith("B") else "USB" if pid.startswith(("C","0A","0B")) else "WP"
    add(bus,pid,name,f.name,proto,features=features)
    for t,p in re.findall(r"'(btleid|btid|usbid|wpid)': '([A-F0-9]{4})'",s):
        if p!="0000":add({"btleid":"BT","btid":"BT","usbid":"USB","wpid":"WP"}[t],p,name,f.name,proto,features=features)
for pid in ("0B18","0B19"):add("USB",pid,"G522 LIGHTSPEED","descriptors.py","Centurion")
out=Path("Logitech")
data=[rows[k] for k in sorted(rows)]
(out/"catalog.json").write_text(json.dumps(data,ensure_ascii=False,indent=1)+"\n",encoding="utf8")
(out/"aliases.json").write_text(json.dumps(aliases,indent=1)+"\n")
from collections import Counter
print(len(data),Counter(x["Bus"] for x in data),len(aliases))
print([x["Name"] for x in data if x["Bus"]=="WP" and x["Pid"].startswith("C")])

