/* RemasterAim: over-the-shoulder gun aiming for Silent Hill 4 (GOG, exe timestamp 0x41071F62).
   Melee is left exactly as it is. Game addresses for the target search were learned from the public notes of
   the "Silent Hill 4 The Room Remaster" project (Drgwan, GPL-3.0) and checked in this exe; the code is our own. */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include <math.h>

#define G(t,a) (*(volatile t *)(a))
#define SITE_VIEW   0x4EF7D4u     /* call 0x55BE90 : room camera becomes the view, after OTSMod placed it */
#define FN_VIEW     0x55BE90u
#define SITE_SEARCH 0x5415E0u     /* nearest valid enemy (mode) */
#define FN_VALID    0x541250u     /* eax = enemy, (range squared, mode); 2 = ignore Henry's facing */
#define FN_NEXT     0x45E760u     /* next character, 0 = first */
#define FN_KIND     0x537AA0u     /* 1 normal, 2 low target, 0 none */
#define FN_NODEPOS  0x419F70u     /* (skeleton node, out vec4): its position in the world */
#define A_CAM    0xFD5AC0u        /* rows: right, down, forward, eye; Y points down */
#define A_FOV    0xFD5B80u
#define A_WORLD  0xFD5A90u
#define A_TOP    0x1236D4Cu
#define A_PLAYER 0xFD5BA0u
#define A_STATE  0x10A1134u
#define A_TARGET 0x10A115Cu
#define A_TKIND  0x10A1160u
#define A_WEAPON 0x10A1164u       /* 0x10 pistol, 0x11 revolver */
#define A_INPUT  0x6E8EA4u
#define A_DEVICE 0x6E7D94u

static int cfgOn=1, cfgDot=1, cfgZoom=18, cfgAssist=6, cfgSize=25, logOn=1;
static int hooked, lines, lastState=-1, fresh;
static float cam[16], aim, fovOurs=-1, fovGame;
static volatile float turn;
static DWORD camTick, onTarget;
static unsigned lastPick;
static BYTE origView[8], origSearch[8], *tramp;
static void **vtPatched; static void *oldPresent;
static char dir[MAX_PATH];

static void lg(const char *f, ...) {
    char b[300], p[MAX_PATH+32]; va_list a; FILE *h; SYSTEMTIME t;
    if (!logOn || lines++ > 2000) return;
    va_start(a,f); vsnprintf(b,sizeof b,f,a); va_end(a);
    snprintf(p,sizeof p,"%s\\RemasterAim.log",dir);
    if (!(h=fopen(p, lines==1?"w":"a"))) return;
    GetLocalTime(&t); fprintf(h,"[%02d:%02d:%02d.%03d] %s\n",t.wHour,t.wMinute,t.wSecond,t.wMilliseconds,b); fclose(h);
}

static int gun(void) { int w=G(int,A_WEAPON); return w==0x10 || w==0x11; }
static int posing(void) { unsigned o=G(unsigned,A_INPUT); return o && (G(unsigned,o+0x10)&(1u<<15)); }
static int third(void) { return G(int,A_TOP)==6 && G(int,A_WORLD)!=1 && G(unsigned,A_PLAYER); }
static int live(void) { return fresh && GetTickCount()-camTick<200; }
static int aiming(void) { return cfgOn && third() && gun() && posing(); }

static int valid(unsigned c, float range2) {
    int r; unsigned a,d; memcpy(&a,&range2,4);
    __asm__ volatile("pushl $2\n pushl %4\n call *%5\n addl $8,%%esp":"=a"(r),"=c"(d),"=d"(d):"0"(c),"r"(a),"r"(FN_VALID):"memory","cc","st","st(1)","st(2)","st(3)","st(4)","st(5)","st(6)","st(7)");
    return r!=0;
}

/* How close the aim line passes to the body part a-b; *k = how far along the line. Negative *k = behind the camera. */
static float gap(const float *o, const float *d, const float *a, const float *b, float *k) {
    float u[3]={b[0]-a[0],b[1]-a[1],b[2]-a[2]}, w[3]={a[0]-o[0],a[1]-o[1],a[2]-o[2]};
    float dd=d[0]*d[0]+d[1]*d[1]+d[2]*d[2], uu=u[0]*u[0]+u[1]*u[1]+u[2]*u[2], du=d[0]*u[0]+d[1]*u[1]+d[2]*u[2];
    float dw=d[0]*w[0]+d[1]*w[1]+d[2]*w[2], uw=u[0]*w[0]+u[1]*w[1]+u[2]*w[2], q=dd*uu-du*du, s=0;
    if (uu>1e-3f && q>1e-3f*dd*uu) { s=(du*dw-dd*uw)/q; s=s<0?0:s>1?1:s; }
    *k=(dw+s*du)/dd;
    float x=w[0]+s*u[0]-*k*d[0], y=w[1]+s*u[1]-*k*d[1], z=w[2]+s*u[2]-*k*d[2]; *k*=sqrtf(dd);
    return sqrtf(x*x+y*y+z*z);
}

/* Aim line against the enemy's own skeleton, so it follows the real body: standing, jumping or lying down.
   enemy+41Ch -> +14h model -> +E0h skeleton { +10h nodes of 70h bytes, +14h count }, node +50h = parent.
   Returns the number of usable bones; *best = distance along the line, or 1e30 when it misses. */
static float front;      /* along the aim line, where Henry stands: nothing nearer than that is in front of his gun */
static int bones(unsigned c, const float *e, float *best) {
    unsigned w=G(unsigned,c+0x41C), m=w?G(unsigned,w+0x14):0, sk=m?G(unsigned,m+0xE0):0, nd=sk?G(unsigned,sk+0x10):0;
    int n=sk?G(int,sk+0x14):0, used=0; static float p[128][4]; static BYTE ok[128];
    *best=1e30f; if (!nd || n<4 || n>128) return 0;
    for (int i=0;i<n;i++) {
        ((void(__cdecl*)(unsigned,float*))FN_NODEPOS)(nd+i*0x70u,p[i]);
        float x=p[i][0]-e[0], y=p[i][1]-e[1], z=p[i][2]-e[2]; ok[i]=x*x+y*y+z*z<500.f*500.f; used+=ok[i];
    }
    if (used<4) return 0;
    for (int i=0;i<n;i++) {
        unsigned pa=G(unsigned,nd+i*0x70u+0x50); int j=pa>=nd && pa<nd+n*0x70u ? (int)((pa-nd)/0x70u) : -1; float k,g;
        if (!ok[i] || j<0) continue;                                   /* the root is a point on the floor, not a body part */
        if (!ok[j] || !G(unsigned,nd+j*0x70u+0x50)) j=i;               /* no "bone" from the floor up to the hips */
        g=gap(cam+12,cam+8,p[i],p[j],&k);
        if (k>front && g<=cfgSize+cfgAssist*k/1000.0f && k<*best) *best=k;
    }
    return used;
}

/* The enemy the middle of the screen points at, or 0. */
static unsigned pick(void) {
    float bestk=1e30f; unsigned best=0; int n=0; static int said; unsigned pl=G(unsigned,A_PLAYER);
    float x=cam[8], z=cam[10], l=sqrtf(x*x+cam[9]*cam[9]+z*z), h=sqrtf(x*x+z*z); front=0;
    if (pl && h>0.1f) front=((G(float,pl+0x40)-cam[12])*x+(G(float,pl+0x48)-cam[14])*z)/(h*h)*l;      /* measured on the floor plane */
    if (front<0) front=0;
    for (unsigned c=((unsigned(__cdecl*)(unsigned))FN_NEXT)(0); c && n<64; c=((unsigned(__cdecl*)(unsigned))FN_NEXT)(c), n++) {
        unsigned q=G(unsigned,c+0x408); if (!q) continue;
        float e[3]={G(float,q+0x10),G(float,q+0x14),G(float,q+0x18)}, k; int t=G(int,q+0x20), used=bones(c,e,&k);
        if (!used) {                                                   /* no skeleton: a slim upright body */
            float h=t==10?110.f:290.f, r=t==10?40.f:35.f, a[3]={e[0],e[1]-r,e[2]}, b[3]={e[0],e[1]-h+r,e[2]}, g=gap(cam+12,cam+8,a,b,&k);
            if (k<=front || g>r+cfgAssist*k/1000.0f) k=1e30f;
        }
        if (k<bestk && valid(c,2560000.f)) {
            best=c; bestk=k;
            if (t>=0 && t<31 && !(said&(1<<t))) { said|=1<<t; lg("enemy type %d: %d bones, first hit at distance %.0f",t,used,k); }
        }
    }
    return best;
}

typedef unsigned (__cdecl *SEARCH)(int);
__attribute__((force_align_arg_pointer)) unsigned __cdecl Search(int mode) {
    if (!(cfgOn && third() && gun() && live())) return ((SEARCH)tramp)(mode);
    return pick();
}

static float wrap(float a) { while (a>3.14159265f) a-=6.2831853f; while (a<-3.14159265f) a+=6.2831853f; return a; }

static void dot(BYTE *dev);
static HRESULT WINAPI Present(BYTE *dev, void *a, void *b, HWND w, void *r) {
    if (cfgDot && live() && aiming() && G(int,A_STATE)!=0) dot(dev);
    return ((HRESULT(WINAPI*)(BYTE*,void*,void*,HWND,void*))oldPresent)(dev,a,b,w,r);
}
static void slot(void **p, void *f) { DWORD o; if (!VirtualProtect(p,4,PAGE_READWRITE,&o)) return; InterlockedExchangePointer(p,f); VirtualProtect(p,4,o,&o); }
static void hookDevice(void) {
    BYTE *dev=(BYTE *)G(unsigned,A_DEVICE); if (!dev) return;
    void **vt=*(void ***)dev; if (vtPatched==vt || vt[15]==(void *)Present) return;
    if (vtPatched) return;                                    /* only ever one device class */
    oldPresent=vt[15]; vtPatched=vt; slot(&vt[15],(void *)Present); lg("crosshair ready");
}

/* A small round dot: only clears a few rectangles, so no render state is touched. */
#define VT(o,i) ((*(void ***)(o))[i])
static void dot(BYTE *dev) {
    BYTE *bb=0,*rt=0,*ds=0; DWORD sd[10]={0}, vp[6]; RECT q[40]; int swap;
    if (((HRESULT(WINAPI*)(BYTE*,UINT,int,BYTE**))VT(dev,16))(dev,0,0,&bb)<0 || !bb) return;
    ((HRESULT(WINAPI*)(BYTE*,BYTE**))VT(dev,32))(dev,&rt);
    ((HRESULT(WINAPI*)(BYTE*,BYTE**))VT(dev,33))(dev,&ds);
    ((HRESULT(WINAPI*)(BYTE*,DWORD*))VT(bb,8))(bb,sd);
    ((HRESULT(WINAPI*)(BYTE*,DWORD*))VT(dev,41))(dev,vp);
    int w=(int)sd[6], h=(int)sd[7]; swap=rt!=bb;
    if (w>=320 && h>=200 && w<=16384 && h<=16384) {
        if (swap) ((HRESULT(WINAPI*)(BYTE*,BYTE*,BYTE*))VT(dev,31))(dev,bb,0);
        DWORD full[6]={0,0,(DWORD)w,(DWORD)h,0,0x3F800000};
        ((HRESULT(WINAPI*)(BYTE*,DWORD*))VT(dev,40))(dev,full);
        int R=h/360; if (R<2) R=2; if (R>12) R=12;
        for (int pass=0;pass<2;pass++) {
            int r=pass?R:R+(R+2)/3, n=0;
            for (int y=-r;y<r;y++) { float fy=y+0.5f; int x=(int)(sqrtf(r*r-fy*fy)+0.5f); if (x>0) { q[n].left=w/2-x; q[n].right=w/2+x; q[n].top=h/2+y; q[n].bottom=h/2+y+1; n++; } }
            ((HRESULT(WINAPI*)(BYTE*,DWORD,RECT*,DWORD,DWORD,float,DWORD))VT(dev,36))(dev,(DWORD)n,q,1,pass?(onTarget?0xFFE04838:0xFFF0F0F0):0xFF101010,1.0f,0);
        }
        if (swap && rt) ((HRESULT(WINAPI*)(BYTE*,BYTE*,BYTE*))VT(dev,31))(dev,rt,ds);
        ((HRESULT(WINAPI*)(BYTE*,DWORD*))VT(dev,40))(dev,vp);
    }
    if (ds) ((ULONG(WINAPI*)(BYTE*))VT(ds,2))(ds);
    if (rt) ((ULONG(WINAPI*)(BYTE*))VT(rt,2))(rt);
    ((ULONG(WINAPI*)(BYTE*))VT(bb,2))(bb);
}

/* Once per frame of normal play, when the finished camera is handed to the renderer. */
__attribute__((force_align_arg_pointer)) void __cdecl View(float *m) {
    DWORD now=GetTickCount(); float dt=fresh?(now-camTick)/1000.0f:0; if (dt>0.1f) dt=0.1f;
    memcpy(cam,m,64); camTick=now; fresh=1; onTarget=0;
    int on=aiming(), st=G(int,A_STATE);
    if (cfgDot) hookDevice();
    if (gun() && st!=lastState) { lg("gun state %d -> %d, aiming %d",lastState,st,on); lastState=st; }
    float ease=1.0f-expf(-12.0f*dt);
    aim+=((on && st!=0)-aim)*ease;
    if (!on) { turn=0; lastPick=0; }
    if (on && st>=1 && st<=3) {
        unsigned pl=G(unsigned,A_PLAYER), t=pick(), q=t?G(unsigned,t+0x408):0;
        onTarget=t;
        if (G(unsigned,A_TARGET)!=t) { G(int,A_TKIND)=t?((int(__cdecl*)(unsigned))FN_KIND)(t):0; G(unsigned,A_TARGET)=t; }
        if (t!=lastPick) { lg("target %08X type %d kind %d",t,q?G(int,q+0x20):0,G(int,A_TKIND)); lastPick=t; }
        /* OTSMod turns Henry parallel to the camera, which stands beside him: he needs a little more turn to face
           the point the dot is on. FaceStub adds it where OTSMod writes the angle. */
        float x,z,want=0;
        if (q) { x=G(float,q+0x10); z=G(float,q+0x18); } else { x=cam[12]+cam[8]*1500.f; z=cam[14]+cam[10]*1500.f; }
        x-=G(float,pl+0x40); z-=G(float,pl+0x48);
        if (x*x+z*z>6400.f) want=wrap(atan2f(x,z)-atan2f(cam[8],cam[10]));
        if (want>0.6f) want=0.6f;
        if (want<-0.6f) want=-0.6f;
        turn+=(want-turn)*ease;
    }
    float v=G(float,A_FOV); if (v==fovOurs) v=G(float,A_FOV)=fovGame;    /* nobody set it since: start from the real value */
    fovOurs=-1;
    if (aim>0.003f && cfgZoom && v>0.1f && v<2.5f) { fovGame=v; fovOurs=v*(1.0f-aim*cfgZoom/100.0f); G(float,A_FOV)=fovOurs; }
    ((void(__cdecl*)(float*))FN_VIEW)(m);
}

static int swap8(unsigned va, const BYTE *want, const BYTE *neu) {
    DWORD old; LONGLONG o,n; memcpy(&o,want,8); memcpy(&n,neu,8);
    if (!VirtualProtect((void *)va,8,PAGE_EXECUTE_READWRITE,&old)) return 0;
    int ok=InterlockedCompareExchange64((volatile LONGLONG *)va,n,o)==o;
    VirtualProtect((void *)va,8,old,&old); FlushInstructionCache(GetCurrentProcess(),(void *)va,8); return ok;
}
static void rel(BYTE *b, BYTE op, unsigned va, unsigned to) { int r=(int)(to-(va+5)); b[0]=op; memcpy(b+1,&r,4); }
static int cfg(const char *k, int d, int lo, int hi) {
    char p[MAX_PATH+32]; snprintf(p,sizeof p,"%s\\RemasterAim.ini",dir);
    int v=(int)GetPrivateProfileIntA("RemasterAim",k,d,p); return v<lo?lo:v>hi?hi:v;
}

int __stdcall LoadPlugin(int base) {
    static const BYTE v[8]={0xE8,0xB7,0xC6,0x06,0x00,0xA1,0x80,0x5B}, s[8]={0x55,0x8B,0xEC,0x83,0xEC,0x08,0x56,0x57};
    BYTE n[8]; HMODULE me=0; char *q; if (hooked) return 1;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,(LPCSTR)&LoadPlugin,&me);
    GetModuleFileNameA(me,dir,MAX_PATH); if ((q=strrchr(dir,'\\'))) *q=0;
    cfgOn=cfg("enabled",1,0,1); cfgDot=cfg("crosshair",1,0,1); cfgZoom=cfg("zoom_percent",18,0,50); cfgAssist=cfg("aim_assist",6,0,150); cfgSize=cfg("hit_size",25,1,120); logOn=cfg("log",1,0,1);
    lg("RemasterAim 1.2 base %08X",base); if (!cfgOn) return 1;
    if (memcmp((void *)SITE_VIEW,v,8) || memcmp((void *)SITE_SEARCH,s,8)) { lg("different game code, nothing installed"); return 0; }
    if (!tramp && !(tramp=VirtualAlloc(0,32,MEM_COMMIT|MEM_RESERVE,PAGE_EXECUTE_READWRITE))) return 0;
    memcpy(tramp,s,6); rel(tramp+6,0xE9,(unsigned)tramp+6,SITE_SEARCH+6);
    memcpy(origView,v,8); memcpy(origSearch,s,8);
    memcpy(n,s,8); rel(n,0xE9,SITE_SEARCH,(unsigned)Search); n[5]=0x90; if (!swap8(SITE_SEARCH,s,n)) { lg("search hook failed"); return 0; }
    memcpy(n,v,8); rel(n,0xE8,SITE_VIEW,(unsigned)View);
    if (!swap8(SITE_VIEW,v,n)) { BYTE c[8]; memcpy(c,(void *)SITE_SEARCH,8); swap8(SITE_SEARCH,c,s); lg("view hook failed"); return 0; }
    hooked=1; lg("installed"); return 1;
}
/* OTSMod.dll (Zealot 1.2) at +0x1B07: mov [ecx+0CA0FC4h],eax : Henry's facing = camera yaw */
static const BYTE otsWant[8]={0x89,0x81,0xC4,0x0F,0xCA,0x00,0x8B,0x4D};
static unsigned otsAt; static int otsTried;
__attribute__((force_align_arg_pointer)) float __cdecl Face(float a) { float t=turn; return t==0||!live()?a:wrap(a+t); }
__attribute__((naked)) void FaceStub(void) {
    __asm__ volatile("pushl %ecx\n pushl %edx\n pushl %eax\n call _Face\n fstps (%esp)\n popl %eax\n popl %edx\n popl %ecx\n movl %eax,0xCA0FC4(%ecx)\n ret\n");
}
/* The loader runs every plugin's Update one after another inside the game loop, so OTSMod's camera code is not running now. */
int __stdcall Update(void) {
    if (!hooked || otsTried) return 0;
    HMODULE h=GetModuleHandleA("OTSMod.dll"); if (!h) return 0;
    BYTE n[8]; unsigned at=(unsigned)h+0x1B07; MEMORY_BASIC_INFORMATION mi; otsTried=1;
    if (!VirtualQuery((void *)at,&mi,sizeof mi) || mi.State!=MEM_COMMIT || memcmp((void *)at,otsWant,8)) { lg("other OTSMod version, facing not corrected"); return 0; }
    memcpy(n,otsWant,8); rel(n,0xE8,at,(unsigned)FaceStub); n[5]=0x90;
    if (swap8(at,otsWant,n)) { otsAt=at; lg("facing correction ready"); }
    return 0;
}
int __stdcall UnloadPlugin(void) {   /* pinned, so a call already inside stays valid */
    BYTE c[8]; if (!hooked) return 1;
    memcpy(c,(void *)SITE_VIEW,8); swap8(SITE_VIEW,c,origView); memcpy(c,(void *)SITE_SEARCH,8); swap8(SITE_SEARCH,c,origSearch);
    if (vtPatched && vtPatched[15]==(void *)Present) { slot(&vtPatched[15],oldPresent); vtPatched=0; }
    if (otsAt && GetModuleHandleA("OTSMod.dll") && *(BYTE *)otsAt==0xE8) { memcpy(c,(void *)otsAt,8); swap8(otsAt,c,otsWant); }
    otsAt=0; otsTried=0; turn=0; fresh=0; hooked=0; lg("unloaded"); return 1;
}
