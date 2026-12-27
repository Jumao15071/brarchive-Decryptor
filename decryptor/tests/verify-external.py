"""Offline integration tests. Run on Windows with Python 3, JDK 21, PowerShell 7."""
from pathlib import Path
import json
import os
import struct
import subprocess
import sys
import tempfile
import zipfile

project = Path(__file__).resolve().parents[1]
src = project / "app/src/main/java/org/bedrockarchive/mobile"
docs = Path(sys.argv[1]).resolve() if len(sys.argv)>1 else None
work = Path(tempfile.mkdtemp(prefix="mcb-test-"))
print("Test outputs", work)
subprocess.run(["pwsh","-File",project/"tests/build-probe.ps1","-Work",work],check=True)
exe = work/"VerifyWindows.exe"
# The extractor must work even when Windows temp paths cannot be used.
blocked=work/"not-a-directory"
blocked.write_text("test")
probe_env=dict(os.environ,TEMP=str(blocked),TMP=str(blocked))
subprocess.run(["javac","-encoding","UTF-8","-d",work,project/"tests/Strings.java",
                project/"tests/VerifyMcb.java",*[src/(n+".java") for n in
                ("Batch","Mcb","Schemas","Archive","JsonLayout")]],check=True)

def text(value):
    data = value.encode()
    assert len(data)<128
    return bytes([len(data)])+data

def mcb(key,version):
    return struct.pack("<4sHHHBB",b"\x7fMCB",*version,0,0)+text(key)

def check(a,b):
    if isinstance(a,dict):
        assert isinstance(b,dict) and a.keys()==b.keys()
        for k in a:
            check(a[k],b[k])
    elif isinstance(a,list):
        assert isinstance(b,list) and len(a)==len(b)
        for x,y in zip(a,b):
            check(x,y)
    elif isinstance(a,float) or isinstance(b,float):
        assert struct.pack("<f",a)==struct.pack("<f",b)
    else:
        assert a==b and type(a)==type(b), (a,b)

def run(label,source,schema,count,expected=None,invalid=None):
    target=work/label
    target.mkdir()
    if isinstance(source,bytes):
        with zipfile.ZipFile(target/"source.zip","w") as archive:
            archive.writestr("sample.json",source)
        source=target/"source.zip"
    proc=subprocess.run([exe,"--unpack",source,target/"win.zip","--mcb-only","--schema",schema],
                        creationflags=subprocess.CREATE_NO_WINDOW,env=probe_env)
    assert proc.returncode==(2 if invalid is not None else 0), label
    proc=subprocess.run(["java","-Xmx128m","-cp",work,"org.bedrockarchive.mobile.VerifyMcb",
                         target,source,project/"localization/mcb-schema.txt",schema,
                         *(["--expect-preserved"] if invalid is not None else [])])
    assert proc.returncode==0,label
    with zipfile.ZipFile(target/"win.zip") as a, zipfile.ZipFile(target/"java.zip") as b:
        assert len(a.namelist())==count and sorted(a.namelist())==sorted(b.namelist())
        for name in a.namelist():
            if invalid is not None:
                assert a.read(name)==b.read(name)==invalid
            else:
                value=json.loads(a.read(name))
                check(value,json.loads(b.read(name)))
                if expected is not None:
                    check(value,expected)
    print("PASS",label,count)

folder=work/"custom"
folder.mkdir()
root={"$id":"/demo/root.json","title":"demo:test","x-format-version":"1.0.0",
      "type":"object","required":["n","branch"],"properties":{
          "branch":{"x-ordinal-index":1,"oneOf":[{"type":"boolean","x-ordinal-index":0},
                    {"type":"string","x-ordinal-index":2}]},
          "n":{"$ref":"./values.json#/definitions/count","x-ordinal-index":0},
          "note":{"type":"string","x-ordinal-index":2}}}
value={"$id":"/demo/values.json","definitions":{
    "count":{"type":["null","integer"],"x-underlying-type":"uint16"}}}
for name,doc in (("root",root),("values",value)):
    (folder/(name+".json")).write_text(json.dumps(doc))
data=mcb("demo:test",(1,0,4))+struct.pack("<HB",513,2)+text("hello")+b"\0"
expected={"format_version":"1.0.4","demo:test":{"n":513,"branch":"hello"}}
run("folder",data,folder,1,expected)
run("trailing",data+b"x",folder,1,invalid=data+b"x")
run("truncated",data[:-1],folder,1,invalid=data[:-1])
with zipfile.ZipFile(work/"custom.zip","w") as z:
    for f in folder.iterdir():
        z.write(f,f.name)
run("custom-zip",data,work/"custom.zip",1,expected)
(folder/"values.json").unlink()
run("missing-ref",data,folder,1,invalid=data)
unknown=mcb("demo:unknown",(1,0,4))
run("missing-root",unknown,folder,1,invalid=unknown)
# Force the disk staging path with a valid archive and a large unused data tail.
with zipfile.ZipFile(work/"large.zip","w",compression=zipfile.ZIP_DEFLATED) as z:
    header=struct.pack("<QII",0x267052A0B125277D,1,1)
    entry=struct.pack("<B247sII",11,b"sample.json",0,len(data))
    z.writestr("large.brarchive",header+entry+data+bytes(17*1024*1024))
run("large",work/"large.zip",work/"custom.zip",1,expected)
assert not list((work/"large").glob(".brarchive*.tmp"))
if docs:
    preview=docs/"bds-docs-preview.zip"
    for server,schema,total in [("1.26.71.1",docs/"bds-docs-stable-1.26.70.zip",312),
                                ("1.27.0.22",preview,384)]:
        run(server,docs/("bedrock-server-"+server+".zip"),schema,total)

    # Synthetic particle with a hashed component and a tagged Bezier curve.
    component="minecraft:emitter_rate_instant"
    h=2166136261
    for b in component.encode():
        h=((h^b)*16777619)&0xffffffff
    def number(n):
        return struct.pack("<Bf",1,n)
    binary=(mcb("particle_effect",(1,27,0))+text("demo:dust")+text("basic")+text("demo/tex")
            +struct.pack("<II",1,h)+number(5)+b"\1\1"+text("variable.size")+b"\1"
            +text("bezier")+b"\0\4"+b"".join(number(n) for n in (0,1,1,0))
            +b"\0"+text("variable.age")+number(1)+b"\0")
    expected={"format_version":"1.27.0","particle_effect":{
        "description":{"identifier":"demo:dust","basic_render_parameters":{
            "material":"basic","texture":"demo/tex"}},
        "components":{component:{"num_particles":5}},
        "curves":{"variable.size":{"type":"bezier","nodes":[0,1,1,0],
                                   "input":"variable.age","horizontal_range":1}}}}
    run("particle",binary,preview,1,expected)

