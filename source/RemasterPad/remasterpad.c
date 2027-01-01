/* RemasterPad: XInput layer for Silent Hill 4 (GOG, exe timestamp 0x41071F62).
   Loaded by Zealot's plugin loader: LoadPlugin(base) / Update() / UnloadPlugin(). */
#include <windows.h>
#include <stdio.h>
#include <string.h>

typedef struct { WORD b; BYTE lt, rt; SHORT lx, ly, rx, ry; } PAD;
typedef struct { DWORD packet; PAD p; } XSTATE;
typedef DWORD (WINAPI *XGET)(DWORD, XSTATE *);
XGET gGet;                       /* the test harness replaces this */
int gTest;

/* game addresses (absolute, the exe has no relocations) */
#define SITE_EDGE  0x407BABu     /* mov ecx,[ebx+10h]; mov eax,[ebx+14h] : held/previous action masks */
#define SITE_STICK 0x553D38u     /* call 0x407480 : four int16 stick axes, Y up */
#define SITE_PAGE  0x525AC1u     /* call 0x5542C0 : pressed buttons, read by the three Settings pages */
#define G(t,a) (*(volatile t *)(a))
#define A_STATE 0x10A1134u       /* Henry's action state; 0x14 back dodge, 0x15 side dodge */
#define A_TOP   0x1236D4Cu       /* 6 = in game */
#define A_WORLD 0x0FD5A90u       /* 1 = Room 302, first person */

/* action bits, order of the binding table at 0x5FF358 */
enum { B_CANCEL=1<<4, B_ACTION=1<<6, B_EVADE=1<<8, B_SKIP=1<<9, B_PAUSE=1<<10,
       B_LEFT=1<<12, B_REAR=1<<13, B_RIGHT=1<<14, B_POSE=1<<15, B_RUN=1<<16, B_SCRAP=1<<18 };

static int cfgOn=1, dzR=12, dzL=20, curveR=65, leftAna=1, invY, trig=60, rtAuto=1, bAuto=1, gunSpeed=60, logOn=1;
static BYTE origEdge[8], origStick[8];
static int hooked, padIdx=-1, retry;
static XSTATE cur;
static unsigned injOld;
static BYTE origPage[8]; static int pageHook, pageSeen, pageBtn, pagePrev;
static int rtFrames, rtReady, rtHeld, rtSeq, rtPrev, dodge, dodgeDir, bPrev, lastState=-1, lines;
static char dir[MAX_PATH];

static void lg(const char *f, ...) {
    char b[300], p[MAX_PATH+32]; va_list a; FILE *h; SYSTEMTIME t;
    if (!logOn || lines++ > 3000) return;
    va_start(a,f); vsnprintf(b,sizeof b,f,a); va_end(a);
    snprintf(p,sizeof p,"%s\\RemasterPad.log",dir);
    if (!(h=fopen(p, lines==1?"w":"a"))) return;
    GetLocalTime(&t); fprintf(h,"[%02d:%02d:%02d.%03d] %s\n",t.wHour,t.wMinute,t.wSecond,t.wMilliseconds,b); fclose(h);
}

static int focused(void) {
    DWORD pid=0; if (gTest) return 1;
    GetWindowThreadProcessId(GetForegroundWindow(),&pid); return pid==GetCurrentProcessId();
}

static int poll(void) {
    XSTATE s;
    if (padIdx>=0) { memset(&s,0,sizeof s); if (gGet((DWORD)padIdx,&s)==0) { cur=s; return 1; } padIdx=-1; retry=0; }
    memset(&cur,0,sizeof cur);
    if (retry-- > 0) return 0;               /* an empty slot is slow to query */
    retry=60;
    for (int i=0;i<4;i++) { memset(&s,0,sizeof s); if (gGet((DWORD)i,&s)==0) { padIdx=i; cur=s; lg("controller in slot %d",i); return 1; } }
    return 0;
}

/* Called once per game input poll, after keyboard+DirectInput, before the pressed/released masks are made. */
__attribute__((force_align_arg_pointer)) void __cdecl Inject(BYTE *obj) {
    unsigned *held=(unsigned *)(obj+0x10), inj=0;
    int ok=cfgOn && focused() && poll();
    int third=G(int,A_TOP)==6 && G(int,A_WORLD)!=1, st=G(int,A_STATE);
    if (ok) {
        WORD b=cur.p.b; int lt=cur.p.lt>trig, rt=cur.p.rt>trig, bb=(b&0x2000)!=0;
        /* Menu, View, X, Y, L3 and the D-pad stay with input.ini */
        int sh=b&0x0300;
        if (pageSeen>0) {
            /* Settings: RB next page, LB previous page (the game's own page actions). One page per press. */
            pageSeen--;
            if (!pageBtn && (sh&~pagePrev)) pageBtn=sh&~pagePrev;
            if (!(sh&pageBtn)) pageBtn=0;
            if (pageBtn&0x0200) inj|=B_RIGHT; else if (pageBtn&0x0100) inj|=B_LEFT;
        } else {
            pageBtn=0;
            if (sh&0x0200) inj|=B_REAR;                    /* RB */
            if (sh&0x0100) inj|=B_RUN;                     /* LB */
        }
        pagePrev=sh;
        if (b&0x1000) inj|=B_ACTION;                       /* A (Enter comes from input.ini) */
        if (lt) inj|=B_POSE;
        if (third) {
            /* RT: attack. The game strikes when Action is let go while the weapon is still up, so without LT:
               1 = raise the weapon and press Action, 2 = let go of Action but keep the weapon up until the swing ends.
               States seen in game: 1 raising, 2 charging/swinging, 3 stance, 99 lowering, 0 free. */
            if (lt || !rtAuto) { if (rt) inj|=B_ACTION; rtSeq=0; }
            else {
                if (rt && !rtPrev) { rtFrames=rtReady=0; rtSeq=1; }
                if (rtSeq==1) {
                    inj|=B_POSE; rtFrames++;
                    if (st>=1 && st<=3) rtReady++;
                    if (rtReady>=2) inj|=B_ACTION;
                    if (st==2||st==3) rtHeld++; else rtHeld=0;
                    if (!rt && rtHeld>=4) { rtSeq=2; rtFrames=0; inj&=~(unsigned)B_ACTION; }
                    else if (!rt && rtFrames>150) rtSeq=0;                 /* no weapon, or interrupted */
                } else if (rtSeq==2) {
                    inj|=B_POSE; rtFrames++;
                    if ((st==3 && rtFrames>6) || (st!=2 && st!=3) || rtFrames>240) { lg("strike finished after %d frames, state %d",rtFrames,st); rtSeq=0; }
                }
                if (rtSeq!=1) rtHeld=0;
            }
            rtPrev=rt;
            /* B: dodge. The game only dodges from the weapon stance, so hold it and pulse until it starts. */
            if (bb && !bPrev && !dodge && (lt || bAuto)) {
                rtSeq=0; inj&=~(unsigned)B_ACTION; if (b&0x1000) inj|=B_ACTION;
                dodge=1; dodgeDir=0;
                int ax=cur.p.lx<0?-cur.p.lx:cur.p.lx, ay=cur.p.ly<0?-cur.p.ly:cur.p.ly;
                if (ax>12000 && ax>ay) dodgeDir=cur.p.lx<0?-1:1;
            }
            if (dodge) {
                inj|=B_POSE; inj&=~(unsigned)B_RUN;
                if (st==0x14||st==0x15) { if (dodge<100) { lg("dodge started after %d frames",dodge); dodge=100; } }
                else if (dodge<100 && (dodge&1)==0) inj|=dodgeDir<0?B_LEFT:dodgeDir>0?B_RIGHT:B_EVADE;
                dodge++;
                if ((dodge>40 && dodge<100) || dodge>103) { if (dodge<100) lg("dodge did not start, state %d",st); dodge=0; }
            }
        } else { rtSeq=rtPrev=0; dodge=0; }
        bPrev=bb;
    } else { rtSeq=rtPrev=dodge=bPrev=0; }
    *held=(*held & ~injOld)|inj;
    if (third && st!=lastState) { lg("state %d -> %d  held %05X  lt %d rt %d",lastState,st,*held,cur.p.lt,cur.p.rt); lastState=st; }
    injOld=inj;
}

static int isqrt(int v) { unsigned r=0,b=1u<<30,n=(unsigned)v; while (b>n) b>>=2; while (b) { if (n>=r+b) { n-=r+b; r=(r>>1)+b; } else r>>=1; b>>=2; } return (int)r; }

/* Radial dead zone + curve. Returns 0 inside the dead zone. */
static int shape(SHORT ix, SHORT iy, int dz, int curve, SHORT *ox, SHORT *oy) {
    int x=ix/2, y=iy/2, m=isqrt(x*x+y*y), lo=16383*dz/100, hi=15800;
    if (m<=lo || lo>=hi) return 0;
    double t=m>=hi?1.0:(double)(m-lo)/(hi-lo);
    double k=curve/100.0; t=t*((1.0-k)+k*t);
    double X=x*t*32767.0/m, Y=y*t*32767.0/m;
    *ox=(SHORT)X; *oy=(SHORT)Y; return 1;
}

typedef void (__cdecl *GETAXES)(SHORT *, SHORT *, SHORT *, SHORT *);
__attribute__((force_align_arg_pointer)) void __cdecl Axes(SHORT *lx, SHORT *ly, SHORT *rx, SHORT *ry) {
    SHORT x,y;
    ((GETAXES)0x407480)(lx,ly,rx,ry);
    if (!cfgOn || padIdx<0) return;
    if (shape(cur.p.rx,cur.p.ry,dzR,curveR,&x,&y)) {
        int w=G(int,0x10A1164);                  /* pistol, revolver: slower camera while the gun is up */
        if ((injOld&B_POSE) && (w==0x10||w==0x11)) { x=(SHORT)(x*gunSpeed/100); y=(SHORT)(y*gunSpeed/100); }
        *rx=x; *ry=invY?(SHORT)-y:y;
    }
    if (leftAna && shape(cur.p.lx,cur.p.ly,dzL,0,&x,&y)) { *lx=x; *ly=y; }
}

static int __cdecl PageButtons(int p) { pageSeen=10; return ((int(__cdecl *)(int))0x5542C0)(p); }

__attribute__((naked)) void EdgeStub(void) {
    __asm__ volatile(
        "pushal\n pushfl\n cld\n pushl %ebx\n call _Inject\n addl $4,%esp\n popfl\n popal\n"
        "movl 0x10(%ebx),%ecx\n movl 0x14(%ebx),%eax\n ret\n");
}

static int swap8(unsigned va, const BYTE *want, const BYTE *neu) {
    DWORD old; LONGLONG o,n;
    memcpy(&o,want,8); memcpy(&n,neu,8);
    if (!VirtualProtect((void *)va,8,PAGE_EXECUTE_READWRITE,&old)) return 0;
    int ok=InterlockedCompareExchange64((volatile LONGLONG *)va,n,o)==o;
    VirtualProtect((void *)va,8,old,&old); FlushInstructionCache(GetCurrentProcess(),(void *)va,8);
    return ok;
}
static void rel(BYTE *b, unsigned va, void *f) { int r=(int)((unsigned)f-(va+5)); b[0]=0xE8; memcpy(b+1,&r,4); }

static int cfg(const char *k, int d, int lo, int hi) {
    char p[MAX_PATH+32]; snprintf(p,sizeof p,"%s\\RemasterPad.ini",dir);
    int v=(int)GetPrivateProfileIntA("RemasterPad",k,d,p); return v<lo?lo:v>hi?hi:v;
}

int __stdcall LoadPlugin(int base) {
    static const BYTE e[8]={0x8B,0x4B,0x10,0x8B,0x43,0x14,0x8B,0xD1}, s[8]={0xE8,0x43,0x37,0xEB,0xFF,0x83,0xC4,0x10};
    BYTE n[8]; HMODULE me=0,x; char *q;
    if (hooked) return 1;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,(LPCSTR)&LoadPlugin,&me);
    GetModuleFileNameA(me,dir,MAX_PATH); if ((q=strrchr(dir,'\\'))) *q=0;
    cfgOn=cfg("enabled",1,0,1); dzR=cfg("right_deadzone",12,0,60); dzL=cfg("left_deadzone",20,0,60); curveR=cfg("right_curve",65,0,100);
    leftAna=cfg("left_analog",1,0,1); invY=cfg("invert_y",0,0,1); gunSpeed=cfg("gun_aim_speed",60,10,100); trig=cfg("trigger_threshold",60,1,250);
    rtAuto=cfg("rt_auto_ready",1,0,1); bAuto=cfg("b_auto_ready",1,0,1); logOn=cfg("log",1,0,1);
    lg("RemasterPad 1.3 base %08X",base);
    if (!gGet) {
        x=LoadLibraryA("xinput1_4.dll"); if (!x) x=LoadLibraryA("xinput9_1_0.dll");
        gGet=x?(XGET)(void *)GetProcAddress(x,"XInputGetState"):0;
    }
    if (!gGet) { lg("XInput not available"); return 0; }
    if (memcmp((void *)SITE_EDGE,e,8) || memcmp((void *)SITE_STICK,s,8)) { lg("different game code, nothing installed"); return 0; }
    memcpy(origEdge,e,8); memcpy(origStick,s,8);
    memcpy(n,s,8); rel(n,SITE_STICK,(void *)Axes); if (!swap8(SITE_STICK,s,n)) { lg("stick hook failed"); return 0; }
    memcpy(n,e,8); rel(n,SITE_EDGE,(void *)EdgeStub); n[5]=0x90;
    if (!swap8(SITE_EDGE,e,n)) { BYTE c[8]; memcpy(c,(void *)SITE_STICK,8); swap8(SITE_STICK,c,s); lg("button hook failed"); return 0; }
    { static const BYTE g[8]={0xE8,0xFA,0xE7,0x02,0x00,0x57,0x8B,0xF0};
      memcpy(n,g,8); rel(n,SITE_PAGE,(void *)PageButtons); pageHook=!memcmp((void *)SITE_PAGE,g,8) && swap8(SITE_PAGE,g,n); memcpy(origPage,g,8); }
    hooked=1; lg("installed, settings pages %s",pageHook?"on RB/LB":"not available"); return 1;
}
int __stdcall Update(void) { return 0; }
int __stdcall UnloadPlugin(void) {   /* the DLL is pinned, so a call already inside it stays valid */
    BYTE c[8]; if (!hooked) return 1;
    memcpy(c,(void *)SITE_EDGE,8); swap8(SITE_EDGE,c,origEdge); memcpy(c,(void *)SITE_STICK,8); swap8(SITE_STICK,c,origStick);
    if (pageHook) { memcpy(c,(void *)SITE_PAGE,8); swap8(SITE_PAGE,c,origPage); pageHook=0; }
    hooked=0; lg("unloaded"); return 1;
}
