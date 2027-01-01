/* RemasterTex: swaps Silent Hill 4's DXT textures for high-resolution versions at draw time.
   No game file is changed. Key = crc32+adler32 of the original top mip, file = plugins\RemasterTex\<key>.dds */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
typedef HRESULT (__stdcall *F2)(void *, DWORD, void *);
typedef HRESULT (__stdcall *FRESET)(void *, void *);
typedef ULONG   (__stdcall *FREL)(void *);
typedef HRESULT (__stdcall *FUNLOCK)(void *, UINT);
typedef HRESULT (__stdcall *FSURF)(void *, UINT, void **);
typedef struct { INT pitch; BYTE *bits; } LR;
typedef struct { DWORD fmt, type, usage, pool; UINT size; DWORD ms; UINT w, h; } DESC8;
#define VT(o) (*(void ***)(o))
#define M(o,i,T) ((T)VT(o)[i])
typedef HRESULT (__stdcall *FCREATE)(void *, UINT, UINT, UINT, DWORD, DWORD, DWORD, void **);
typedef HRESULT (__stdcall *FUPD)(void *, void *, void *);
typedef HRESULT (__stdcall *FDESC)(void *, UINT, DESC8 *);
typedef HRESULT (__stdcall *FLOCK)(void *, UINT, LR *, const RECT *, DWORD);

void **gDevVar=(void **)0x6E7D94;            /* the game's device pointer */
#define N 8192
enum { S_NEW=1, S_NONE, S_WAIT, S_READY, S_HI };
typedef struct E { void *tex, *hi; unsigned crc, ad; int st, recheck, tries, ar, inq; BYTE *buf; DWORD len; struct E *qn; } ENT;
static ENT tab[N]; static int used;
static CRITICAL_SECTION cs; static HANDLE sem, thr; static volatile LONG quit;
static ENT *qh, *qt;
static char dir[MAX_PATH]; static int cfgOn=1, logOn=1, inited, lines;
static ULONGLONG *idx, *idxAr; static int nidx, nidxAr;
volatile char *gLang=(volatile char *)0x1091AE1;     /* the game's language option, see RemasterArabic */
#define ARABIC (*gLang==6)
static int curAr;
static F2 oSet; static FRESET oReset; static FREL oRel; static FUNLOCK oUnl; static FSURF oSurf; static void **texVt, **devVt;
static void *curDev; static unsigned nSwap, nSeen, nMiss; static LONGLONG hiBytes; static unsigned crcT[4][256];
static int inside;

static void lg(const char *f, ...) {
    char b[300], p[MAX_PATH+32]; va_list a; FILE *h; SYSTEMTIME t; if (!logOn||lines++>1000) return;
    va_start(a,f); vsnprintf(b,sizeof b,f,a); va_end(a); snprintf(p,sizeof p,"%s\\RemasterTex.log",dir);
    if (!(h=fopen(p,lines==1?"w":"a"))) return; GetLocalTime(&t); fprintf(h,"[%02d:%02d:%02d] %s\n",t.wHour,t.wMinute,t.wSecond,b); fclose(h);
}
static void hashRows(const BYTE *p, int pitch, int row, int rows, unsigned *crc, unsigned *ad) {
    unsigned c=~0u, a=1, b=0;
    for (int r=0;r<rows;r++,p+=pitch) {
        for (int i=0;i<row;i+=4) { c^=*(const unsigned *)(p+i); c=crcT[3][c&255]^crcT[2][(c>>8)&255]^crcT[1][(c>>16)&255]^crcT[0][c>>24]; }
        for (int i=0;i<row;) { int n=row-i>4096?4096:row-i; while (n--) { a+=p[i++]; b+=a; } a%=65521; b%=65521; }
    }
    *crc=~c; *ad=(b<<16)|a;
}
static int cmpk(const void *a, const void *b) { ULONGLONG x=*(ULONGLONG *)a, y=*(ULONGLONG *)b; return x<y?-1:x>y; }
static void scan(const char *sub, ULONGLONG **pi, int *pn) {
    ULONGLONG *idx=0; int nidx=0;
    WIN32_FIND_DATAA f; char p[MAX_PATH+32]; HANDLE h; int cap=0; snprintf(p,sizeof p,"%s\\%s\\*.dds",dir,sub);
    if ((h=FindFirstFileA(p,&f))==INVALID_HANDLE_VALUE) return;
    do { if (strlen(f.cFileName)!=20) continue; if (nidx==cap) { cap=cap?cap*2:4096; idx=realloc(idx,cap*8); } idx[nidx++]=_strtoui64(f.cFileName,0,16); } while (FindNextFileA(h,&f));
    FindClose(h); qsort(idx,nidx,8,cmpk); *pi=idx; *pn=nidx;
}
static unsigned slot(void *t) { return ((unsigned)t>>3)*2654435761u>>19; }
static ENT *find(void *t, int add) {
    unsigned i=slot(t); for (int n=0;n<N;n++,i=(i+1)&(N-1)) { if (tab[i].tex==t) return &tab[i]; if (!tab[i].tex) { if (!add||used>N/2) return 0; used++; memset(&tab[i],0,sizeof tab[i]); tab[i].tex=t; tab[i].st=S_NEW; return &tab[i]; } } return 0;
}
/* drop the replacement; an entry waiting for the reader thread is detached by clearing its state */
static void dropHi(ENT *e) { if (e->hi) { inside++; M(e->hi,2,FREL)(e->hi); inside--; e->hi=0; hiBytes-=e->len; } if (e->buf) { free(e->buf); e->buf=0; } }
#define DEAD ((void *)1)

static DWORD WINAPI reader(void *u) {
    for (;;) {
        WaitForSingleObject(sem,INFINITE); if (quit) return 0;
        EnterCriticalSection(&cs); ENT *e=qh; if (e) { qh=e->qn; if (!qh) qt=0; e->inq=0; } 
        unsigned c=e?e->crc:0, a=e?e->ad:0; void *t=e?e->tex:0; int ar=e?e->ar:0; LeaveCriticalSection(&cs); if (!e) continue;
        char p[MAX_PATH+40]; snprintf(p,sizeof p,"%s\\%s\\%08x%08x.dds",dir,ar?"RemasterTexAr":"RemasterTex",c,a);
        HANDLE h=CreateFileA(p,GENERIC_READ,FILE_SHARE_READ,0,OPEN_EXISTING,FILE_FLAG_SEQUENTIAL_SCAN,0); BYTE *b=0; DWORD n=0,g=0;
        if (h!=INVALID_HANDLE_VALUE) { n=GetFileSize(h,0); if (n>128&&n<64u<<20&&(b=malloc(n))&&(!ReadFile(h,b,n,&g,0)||g!=n)) { free(b); b=0; } CloseHandle(h); }
        EnterCriticalSection(&cs);
        if (e->tex==t&&e->st==S_WAIT&&e->crc==c&&e->ad==a&&e->ar==ar) { e->buf=b; e->len=n; e->st=b?S_READY:S_NONE; } else free(b);
        LeaveCriticalSection(&cs);
    }
}
static void upload(void *dev, ENT *e) {
    BYTE *b=e->buf; UINT h=*(UINT *)(b+12), w=*(UINT *)(b+16), mips=*(UINT *)(b+28); DWORD fmt=*(DWORD *)(b+84); void *s=0,*d=0; UINT off=128, bs=fmt==0x31545844?8:16;
    e->st=S_NONE; inside++;
    if (memcmp(b,"DDS ",4)||w>4096||h>4096||!mips||mips>13||(fmt!=0x31545844&&fmt!=0x35545844&&fmt!=0x33545844)) goto out;
    if (M(dev,20,FCREATE)(dev,w,h,mips,0,fmt,2,&s)<0) goto out;
    for (UINT l=0;l<mips;l++) {
        UINT bw=((w>>l)+3)/4, bh=((h>>l)+3)/4; LR r; if (!bw) bw=1; if (!bh) bh=1; if (off+bw*bh*bs>e->len) goto out;
        if (M(s,16,FLOCK)(s,l,&r,0,0)<0) goto out;
        for (UINT y=0;y<bh;y++) memcpy(r.bits+y*r.pitch,b+off+y*bw*bs,bw*bs);
        M(s,17,FUNLOCK)(s,l); off+=bw*bh*bs;
    }
    if (M(dev,20,FCREATE)(dev,w,h,mips,0,fmt,0,&d)<0) { d=0; goto out; }
    if (M(dev,29,FUPD)(dev,s,d)<0) { M(d,2,FREL)(d); d=0; goto out; }
    e->hi=d; e->st=S_HI; hiBytes+=e->len; nSwap++;
    if (nSwap<=5||nSwap%100==0) lg("%u textures replaced, last %08x%08x %ux%u, %d MB",nSwap,e->crc,e->ad,w,h,(int)(hiBytes>>20));
out: if (s) M(s,2,FREL)(s);
    free(b); e->buf=0; if (!e->hi) lg("could not upload %08x%08x",e->crc,e->ad); inside--;
}
static ULONG __stdcall hRel(void *t) {
    ULONG n=oRel(t);
    if (!n && !inside) { EnterCriticalSection(&cs); ENT *e=find(t,0); if (e) { dropHi(e); e->tex=DEAD; e->st=0; } LeaveCriticalSection(&cs); }
    return n;
}
static void dirty(void *t, int again) { if (inside) return; EnterCriticalSection(&cs); ENT *e=find(t,0); if (e) { dropHi(e); e->st=S_NEW; e->recheck=again; } LeaveCriticalSection(&cs); }
static HRESULT __stdcall hUnl(void *t, UINT l) { HRESULT r=oUnl(t,l); dirty(t,0); return r; }
static HRESULT __stdcall hSurf(void *t, UINT l, void **s) { dirty(t,3); return oSurf(t,l,s); }
static void patch(void **p, void *f) { DWORD o; VirtualProtect(p,4,PAGE_READWRITE,&o); InterlockedExchangePointer(p,f); VirtualProtect(p,4,o,&o); }
static void hookTex(void *t) {
    texVt=VT(t); oRel=(FREL)texVt[2]; oSurf=(FSURF)texVt[15]; oUnl=(FUNLOCK)texVt[17];
    patch(&texVt[2],hRel); patch(&texVt[15],hSurf); patch(&texVt[17],hUnl);
}
static void identify(ENT *e) {
    void *t=e->tex; DESC8 d; LR r; e->st=S_NONE; nSeen++;
    if (M(t,14,FDESC)(t,0,&d)<0||(d.fmt!=21&&d.fmt!=0x31545844&&d.fmt!=0x33545844&&d.fmt!=0x35545844)) return;
    if ((d.w&(d.w-1))||(d.h&(d.h-1))) return;                 /* video frames and screen buffers */
    if (d.fmt==21 && ++e->tries>12) return;                  /* redrawn all the time: not a stored picture */
    if (d.w<8||d.h<8||d.w>1024||d.h>1024) return;
    if (M(t,16,FLOCK)(t,0,&r,0,0x10)<0) { nMiss++; if (nMiss<5) lg("texture %ux%u cannot be read, pool %lu",d.w,d.h,d.pool); return; }
    if (d.fmt==21) hashRows(r.bits,r.pitch,d.w*4,d.h,&e->crc,&e->ad); else hashRows(r.bits,r.pitch,d.w/4*(d.fmt==0x31545844?8:16),d.h/4,&e->crc,&e->ad); inside++; oUnl(t,0); inside--;
    ULONGLONG k=((ULONGLONG)e->crc<<32)|e->ad;
    e->ar=curAr && nidxAr && bsearch(&k,idxAr,nidxAr,8,cmpk);
    if (!e->ar && !(nidx && bsearch(&k,idx,nidx,8,cmpk))) { nMiss++; if (nMiss%100==1) lg("%u textures without a replacement, last %08x%08x %ux%u",nMiss,e->crc,e->ad,d.w,d.h); if (e->recheck-->0) e->st=S_NEW; return; }
    e->st=S_WAIT; if (e->inq) return;                     /* already in the queue */
    e->inq=1; e->qn=0; if (qt) qt->qn=e; else qh=e; qt=e; ReleaseSemaphore(sem,1,0);
}
static HRESULT __stdcall hSet(void *dev, DWORD stage, void *t) {
    if (t && !inside) {
        EnterCriticalSection(&cs);
        if (dev!=curDev) { curDev=dev; }
        if (nidxAr && curAr!=ARABIC) {                       /* language changed: look every picture up again */
            curAr=ARABIC; for (int i=0;i<N;i++) if (tab[i].tex>DEAD) { dropHi(&tab[i]); tab[i].st=S_NEW; tab[i].tries=0; }
            lg("pictures in %s",curAr?"Arabic":"the original language");
        }
        if (!texVt) hookTex(t);
        if (VT(t)==texVt) {
            ENT *e=find(t,1);
            if (e) { if (e->st==S_NEW) identify(e); if (e->st==S_READY) upload(dev,e); if (e->hi) t=e->hi; }
        }
        LeaveCriticalSection(&cs);
    }
    return oSet(dev,stage,t);
}
static HRESULT __stdcall hReset(void *dev, void *pp) {       /* video-memory textures must be gone before a reset */
    EnterCriticalSection(&cs); for (DWORD i=0;i<8;i++) oSet(dev,i,0);
    for (int i=0;i<N;i++) if (tab[i].tex>DEAD && tab[i].hi) { dropHi(&tab[i]); tab[i].st=S_NEW; }
    LeaveCriticalSection(&cs); HRESULT r=oReset(dev,pp); lg("device reset %08lx",r); return r;
}
static void hookDev(void) {
    void *d=*gDevVar; if (!d||devVt) return; devVt=VT(d); oSet=(F2)devVt[61]; oReset=(FRESET)devVt[14];
    patch(&devVt[14],hReset); patch(&devVt[61],hSet); lg("device found, %d replacement textures",nidx);
}
static DWORD WINAPI waiter(void *u) { while (!quit && !devVt) { hookDev(); Sleep(5); } return 0; }
int __stdcall LoadPlugin(int base) {
    HMODULE me=0; char *q, p[MAX_PATH+32]; if (inited) return 1; 
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,(LPCSTR)&LoadPlugin,&me);
    GetModuleFileNameA(me,dir,MAX_PATH); if ((q=strrchr(dir,'\\'))) *q=0; snprintf(p,sizeof p,"%s\\RemasterTex.ini",dir);
    cfgOn=GetPrivateProfileIntA("RemasterTex","enabled",1,p); logOn=GetPrivateProfileIntA("RemasterTex","log",1,p); lg("RemasterTex 1.2");
    if (!cfgOn) return 1; scan("RemasterTex",&idx,&nidx); scan("RemasterTexAr",&idxAr,&nidxAr); if (!nidx&&!nidxAr) { lg("no replacement textures"); return 1; }
    for (unsigned i=0;i<256;i++) { unsigned c=i; for (int k=0;k<8;k++) c=c&1?c>>1^0xEDB88320u:c>>1; crcT[0][i]=c; }
    for (int i=0;i<256;i++) for (int k=1;k<4;k++) crcT[k][i]=crcT[k-1][i]>>8^crcT[0][crcT[k-1][i]&255];
    InitializeCriticalSection(&cs); sem=CreateSemaphoreA(0,0,100000,0); thr=CreateThread(0,0,reader,0,0,0); inited=1;
    CloseHandle(CreateThread(0,0,waiter,0,0,0)); return 1;
}
int __stdcall Update(void) { return 0; }
int __stdcall UnloadPlugin(void) { return 1; }        /* pinned: hooks stay valid until the game exits */
