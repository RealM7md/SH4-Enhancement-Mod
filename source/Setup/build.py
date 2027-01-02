"""يبني برنامج التركيب SH4-Mod-Setup.exe من ملفات الإصدار المنشور. python build.py"""
import os,io,zipfile,hashlib,subprocess,math
from concurrent.futures import ThreadPoolExecutor
H='C:/SH4Mod/work/setup/'; R='C:/SH4Mod/release/'; F='C:/SH4Mod/tools/fonts/'; O=H+'obj/'; N='C:/Windows/Microsoft.NET/Framework64/v4.0.30319/'; os.makedirs(O,exist_ok=True)
sums=dict(reversed(l.split()) for l in open(R+'SHA256SUMS.txt') if l.strip()); M='SH4-Enhancement-Mod-1.0.0.zip'
# الحزمة الأساسية من الملف المنشور نفسه
assert hashlib.file_digest(open(R+M,'rb'),'sha256').hexdigest()==sums[M]
with zipfile.ZipFile(R+M) as s, zipfile.ZipFile(O+'payload.zip','w',zipfile.ZIP_DEFLATED) as d:
    for n in sorted(s.namelist()):
        if n.startswith(('files/','licenses/')) or n in ('LICENSE','installer/pad.txt','installer/arabic_font.part'): d.writestr(zipfile.ZipInfo(n,(2027,1,1,0,0,0)),s.read(n),zipfile.ZIP_DEFLATED)
L=[]
for n in sorted(sums):
    if n==M or not n.endswith('.zip'): continue
    with zipfile.ZipFile(R+n) as z: u=sum(i.file_size for i in z.infolist())
    L.append('|'.join(['arabic' if 'Arabic' in n else 'hd',n,str(os.path.getsize(R+n)),str(u),sums[n]]))
assert len(L)==6; open(O+'packs.txt','w',newline='\n').write('\n'.join(L))
# الأيقونة: باب مظلم، عين الباب، وسلسلتان
from PIL import Image,ImageDraw,ImageFilter
S=1024; im=Image.new('RGBA',(S,S)); d=ImageDraw.Draw(im); d.rounded_rectangle((40,20,984,1004),90,fill='#10130f'); d.rectangle((190,90,834,1004),fill='#6c6d5f'); d.rectangle((270,170,754,600),fill='#4b4d42'); d.rectangle((270,680,754,930),fill='#4b4d42')
def chain(a,b):
    n=9; ang=math.degrees(math.atan2(b[1]-a[1],b[0]-a[0]))
    for k in range(n):
        x=a[0]+(b[0]-a[0])*(k+.5)/n; y=a[1]+(b[1]-a[1])*(k+.5)/n; l=Image.new('RGBA',(200,200)); q=ImageDraw.Draw(l)
        if k%2: q.line((35,100,165,100),fill='#0b0c0a',width=58); q.line((40,100,160,100),fill='#a5a798',width=30)
        else: q.rounded_rectangle((22,54,178,146),46,outline='#0b0c0a',width=40); q.rounded_rectangle((30,62,170,138),38,outline='#d3d4c6',width=22)
        l=l.rotate(-ang,resample=Image.BICUBIC); im.alpha_composite(l,(max(0,int(x-100)),max(0,int(y-100))))
chain((90,250),(934,830)); chain((934,250),(90,830))
g=Image.new('RGBA',(S,S)); ImageDraw.Draw(g).ellipse((392,270,632,510),fill='#b93626'); im.alpha_composite(g.filter(ImageFilter.GaussianBlur(40))); d=ImageDraw.Draw(im); d.ellipse((412,290,612,490),fill='#14150f',outline='#0b0c0a',width=16); d.ellipse((452,330,572,450),fill='#f3e7bc')
im.resize((256,256),Image.LANCZOS).save(O+'app.ico',sizes=[(i,i) for i in (16,24,32,48,64,128,256)])
ps="$w=New-Object Resources.ResourceWriter '%s'; foreach($f in @(@('fonts/tajawal-bold.ttf','%s'),@('fonts/amiri-bold.ttf','%s'))){$w.AddResource($f[0],(New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes($f[1]))))}; $w.Close()"
def build(out,extra):
    a=os.path.basename(out)[:-4]; g=O+a+'.g.resources'; subprocess.run(['powershell','-NoProfile','-Command',ps%(g,F+'tajawal/Tajawal-Bold.ttf',F+'amiri/Amiri-Bold.ttf')],check=True)
    c=[N+'csc.exe','/nologo','/target:winexe','/platform:anycpu','/optimize+','/utf8output','/warn:3','/codepage:65001','/out:'+out,'/win32icon:'+O+'app.ico','/win32manifest:'+H+'app.manifest','/lib:'+N+'WPF','/resource:%s,%s.g.resources'%(g,a),'/resource:%spayload.zip,payload.zip'%O,'/resource:%spacks.txt,packs.txt'%O,'/resource:%sMain.xaml,Main.xaml'%H]
    c+=['/r:'+x+'.dll' for x in 'PresentationCore PresentationFramework WindowsBase System.Xaml UIAutomationTypes System.IO.Compression System.IO.Compression.FileSystem'.split()]+extra+[H+f for f in ('App.cs','Engine.cs','Scene.cs')]
    r=subprocess.run([x.replace('/','\\') if x[1:2]==':' else x for x in c],capture_output=True); return out,r.returncode,r.stdout.decode('utf-8','replace')
with ThreadPoolExecutor(2) as e: res=list(e.map(lambda a:build(*a),[(R+'SH4-Mod-Setup.exe',[]),(O+'SetupTest.exe',['/define:TEST'])]))
for o,c,t in res: print(o,c,t,os.path.getsize(o) if not c else '')
raise SystemExit(any(c for _,c,_ in res))
