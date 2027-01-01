/* RemasterArabic: adds Arabic to Silent Hill 4's own Language option (GOG, exe timestamp 0x41071F62).
   It uses the seventh language slot (Korean in the Asian release, closed in this one). Memory patches only:
   the text and font files are new files, so English and the other languages read the game's own data. */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#define G(t,a) (*(volatile t *)(a))
#define AR 6
#define CREDIT_Y 416
#define A_LANG    0x1091AE1u   /* char: 1 English 2 French 3 German 4 Italian 5 Spanish */
#define A_FONT    0x1261C00u
#define A_FILES   0x69F698u    /* {name, size, kind} */
#define A_TEXTS   0x5BF8A0u    /* file ids, [table*7+language] */
#define FN_SETFONT 0x556A40u
#define SITE_FONT0 0x559E0Du
#define SITE_GAP   0x557E26u
#define SITE_CL1   0x5245E6u
#define SITE_CL2   0x52464Du
#define SITE_MENU  0x527B10u   /* title menu drawing */
#define A_CELL2    0x6999BCu   /* cell width of font 2 */
#define A_CYCLE    0x654E50u
#define FN_CYCLE   0x524A20u

static char dir[MAX_PATH]; static int done, lines; static char names[16][40];
static void lg(const char *f, ...) {
    char b[300], p[MAX_PATH+32]; va_list a; FILE *h; if (lines++>200) return;
    va_start(a,f); vsnprintf(b,sizeof b,f,a); va_end(a); snprintf(p,sizeof p,"%s\\RemasterArabic.log",dir);
    if (!(h=fopen(p,lines==1?"w":"a"))) return; fprintf(h,"%s\n",b); fclose(h);
}
/* Arabic letters live in fonts 2 and 3 (large, small); every other language keeps 0 and 1 */
static int pickFont(int n) { return G(char,A_LANG)==AR && (unsigned)n<2 ? n+2 : n; }
/* movies with writing in them: the name table says m_NN.pac, Arabic plays movie\a_NN.pac when that file exists */
#define A_MOVIES 0x60FF78u
static unsigned haveMovie; static int movieAr;
static void movies(void) {
    int ar=G(char,A_LANG)==AR; if (ar==movieAr) return; movieAr=ar;
    for (int i=0;i<14;i++) if (haveMovie>>i&1) G(char,A_MOVIES+0x104*i)=ar?'a':'m';
}
static void findMovies(void) {
    char p[MAX_PATH+64], w[12];
    for (int i=0;i<14;i++) { snprintf(w,sizeof w,"m_%02d.pac",i); if (strcmp((char *)(A_MOVIES+0x104*i),w)) { haveMovie=0; return; }
        snprintf(p,sizeof p,"%s\\..\\movie\\a_%02d.pac",dir,i); if (GetFileAttributesA(p)!=INVALID_FILE_ATTRIBUTES) haveMovie|=1u<<i; }
}
/* The game keeps raw pointers into its font file and only refreshes them when a scene starts. The load/save screen
   reuses that memory, so letters not drawn before came out as noise. The plugin reads from its own copy instead. */
#define A_FONTS 0x1261B98u     /* four pointers, one per font */
static BYTE *fontCopy; static DWORD fontSize; static BYTE *gameFont; static int fontTold;
static int readFont(const char *n, DWORD len) {
    char p[MAX_PATH+64]; HANDLE h; DWORD got=0; BYTE *b; snprintf(p,sizeof p,"%s\\..\\data\\%s",dir,n);
    h=CreateFileA(p,GENERIC_READ,FILE_SHARE_READ,0,OPEN_EXISTING,0,0); if (h==INVALID_HANDLE_VALUE) return 0;
    b=VirtualAlloc(0,len+64,MEM_COMMIT|MEM_RESERVE,PAGE_READWRITE);
    if (b && (!ReadFile(h,b,len,&got,0) || got!=len || *(DWORD *)b!=4)) { VirtualFree(b,0,MEM_RELEASE); b=0; }
    CloseHandle(h);
    if (b) for (int i=0;i<4;i++) if (((DWORD *)b)[1+i]>=len) { VirtualFree(b,0,MEM_RELEASE); return 0; }
    fontCopy=b; fontSize=len; return b!=0;
}
static void keepFont(void) {
    if (!fontCopy) return;
    for (int i=0;i<4;i++) { BYTE *g=*(BYTE **)(A_FONTS+4*i), *own=fontCopy+((DWORD *)fontCopy)[1+i];
        if (g && g!=own) { if (!i) gameFont=g-((DWORD *)fontCopy)[1]; G(BYTE *,A_FONTS+4*i)=own; } }
}
static void __cdecl SetFont(int n) { movies(); keepFont(); G(int,A_FONT)=pickFont(n); }
static void __cdecl Font0(void) { keepFont(); G(int,A_FONT)=pickFont(0); }

#include "credit.h"
/* title credit, drawn with the game's own text code and fading with the menu */
static void __cdecl Credit(void) {
    typedef void (__cdecl *F1)(int); typedef void (__cdecl *DRAW)(int,const void *,int,int,int,int);
    const BYTE *t=G(char,A_LANG)==AR?creditAr:creditEn;
    ((F1)0x556AE0)(G(BYTE,0x1093A54)); ((F1)FN_SETFONT)(1);
    ((F1)0x556A50)(8); ((DRAW)0x50B5B0)(-1,t,258,CREDIT_Y+2,1,0); ((F1)FN_SETFONT)(1);
    ((F1)0x556A90)(0x606060); ((DRAW)0x50B5B0)(-1,t,256,CREDIT_Y,1,0);
    ((F1)FN_SETFONT)(0); ((F1)0x556A50)(0); ((F1)0x556AE0)(0x80);
}
/* The game joins two digits into one wide symbol (code 0xE0 and up). The Arabic fonts only hold letters, so those
   symbols are drawn from the original fonts 0 and 1. */
#define FN_GLYPH 0x5570B0u
static void (__cdecl *glyphOld)(int,int,int);
static void __cdecl Glyph(int c, int x, int y) {
    int f=G(int,A_FONT); if ((f==2||f==3) && (c&0xFFFF)>=0xE0) { G(int,A_FONT)=f-2; glyphOld(c,x,y); G(int,A_FONT)=f; } else glyphOld(c,x,y);
}
/* Load/save screen: the line under the list is written label, colon, value from left to right. Arabic gets it mirrored.
   Every wrapper stands in for one call and passes it on untouched in the other languages. */
typedef void (__cdecl *D4)(int,int,int,int); typedef void (__cdecl *D6)(int,int,int,int,int,int);
typedef void (__cdecl *T3)(const void *,int,int); typedef void (__cdecl *T5)(const void *,int,int,int,int);
typedef const void *(__cdecl *CONV)(const char *);
#define GT4 ((D4)0x50B580u)
#define GT6 ((D6)0x50B5B0u)
#define RT3 ((T3)0x559E70u)
#define RT5 ((T5)0x557660u)
#define CONVERT ((CONV)0x556730u)
#define LASTW G(int,0x1261C28)
#define RIGHT 480
#define LEFT 32
#define isAr() (G(char,A_LANG)==AR)
int saveCount, savePtr;   /* set by the two stubs below */
/* right edge: label, then " :", returns where the value ends */
static int label(int id, int y) { int x=RIGHT; GT6(0,id,x,y,2,0); x-=LASTW+3; RT5(CONVERT(":"),x,y,2,0); return x-LASTW-3; }
__attribute__((force_align_arg_pointer)) void __cdecl SavesC(int a,int id,int x,int y,int h,int v) {
    char b[16]; if (!isAr()) { GT6(a,id,x,y,h,v); return; }
    snprintf(b,sizeof b,"\\h%d",saveCount); RT3(CONVERT(b),LEFT,y); x=LEFT+LASTW+3; RT3(CONVERT(":"),x,y); x+=LASTW+3; GT4(a,id,x,y);
}
__attribute__((force_align_arg_pointer)) void __cdecl LevelC(int a,int id,int x,int y) {
    int lv; if (!isAr()) { GT4(a,id,x,y); return; }
    lv=savePtr?*(int *)(savePtr+0x34):0; x=label(id,y); GT6(a,0x125+lv,x,y,2,0);
}
__attribute__((naked)) void SavesS(void) { __asm__ volatile("movl %ebx,_saveCount\n jmp _SavesC\n"); }
__attribute__((naked)) void LevelS(void) { __asm__ volatile("movl %ebp,_savePtr\n jmp _LevelC\n"); }
static void __cdecl Skip3(const void *t,int x,int y) { if (!isAr()) RT3(t,x,y); }
static void __cdecl Skip4(int a,int id,int x,int y) { if (!isAr()) GT4(a,id,x,y); }
static void __cdecl Ending(int a,int id,int x,int y) { if (!isAr()) GT4(a,id,x,y); else label(id,y); }
static void __cdecl Column(int a,int id,int x,int y,int h,int v) { GT6(a,id,isAr()?512-x:x,y,h,v); }
static int relCall(unsigned va, unsigned to, void *f) {
    BYTE w[5]={0xE8},n[5]={0xE8}; int r=(int)(to-(va+5)); DWORD o; memcpy(w+1,&r,4); r=(int)((unsigned)f-(va+5)); memcpy(n+1,&r,4);
    if (memcmp((void *)va,w,5)) return 0;
    if (f==0) return 1;
    if (!VirtualProtect((void *)va,5,PAGE_EXECUTE_READWRITE,&o)) return 0;
    memcpy((void *)va,n,5); VirtualProtect((void *)va,5,o,&o); FlushInstructionCache(GetCurrentProcess(),(void *)va,5); return 1;
}
static int saveScreen(void) {
    struct { unsigned va,to; void *f; } c[]={ {0x570249,0x50B5B0,(void *)SavesS},{0x5702B8,0x559E70,(void *)Skip3},{0x5702CE,0x50B580,(void *)LevelS},
        {0x5702F4,0x559E70,(void *)Skip3},{0x570311,0x50B580,(void *)Skip4},{0x57035B,0x50B580,(void *)Ending},{0x57037F,0x559E70,(void *)Skip3},
        {0x5703B3,0x50B5B0,(void *)Column},{0x5703DF,0x50B5B0,(void *)Column},{0x57040E,0x50B5B0,(void *)Column},{0x57043D,0x50B5B0,(void *)Column} };
    for (int i=0;i<11;i++) if (!relCall(c[i].va,c[i].to,0)) return 0;      /* all or nothing */
    for (int i=0;i<11;i++) relCall(c[i].va,c[i].to,c[i].f);
    return 1;
}
/* English, Arabic, then the rest: Arabic is one press away from English */
static const char order[6]={1,AR,2,3,4,5};
static int __cdecl Cycle(BYTE *opt) {
    char old=(char)opt[0x11]; opt[0x11]=3;                 /* the game's own code reads the buttons: 3 becomes 4 or 2 */
    int r=((int(__cdecl*)(BYTE*))FN_CYCLE)(opt), d=(char)opt[0x11]-3, i=0;
    while (i<5 && order[i]!=old) i++;
    opt[0x11]=order[(i+(d>0?1:d<0?5:0))%6]; if (d) lg("language %d -> %d",old,opt[0x11]);
    return r;
}
static int put(unsigned va, const void *want, const void *neu, int n) {
    DWORD o; if (memcmp((void *)va,want,n)) return 0;
    if (!VirtualProtect((void *)va,n,PAGE_EXECUTE_READWRITE,&o)) return 0;
    memcpy((void *)va,neu,n); VirtualProtect((void *)va,n,o,&o); FlushInstructionCache(GetCurrentProcess(),(void *)va,n); return 1;
}
static DWORD size(const char *n) {
    char p[MAX_PATH+64]; WIN32_FILE_ATTRIBUTE_DATA a; snprintf(p,sizeof p,"%s\\..\\data\\%s",dir,n);
    return GetFileAttributesExA(p,GetFileExInfoStandard,&a)?a.nFileSizeLow:0;
}
static int entry(const char *n) { for (int i=0;i<728;i++) if (!strcmp(*(char **)(A_FILES+12*i),n)) return i; return -1; }

static BYTE *stub;
int __stdcall LoadPlugin(int base) {
    static const char *T[]={"item_msg","memo_msg","room0","subway0","forest0","water0","building0","home0","hospital0","last0"};
    static const BYTE wSet[10]={0x8B,0x44,0x24,0x04,0xA3,0x00,0x1C,0x26,0x01,0xC3}, w0[10]={0xC7,0x05,0x00,0x1C,0x26,0x01,0,0,0,0},
        wGap[2]={0x85,0xC0}, nGap[2]={0xA8,0x01}, wCl[2]={0x3C,0x06}, nCl[2]={0x3C,0x07},
        wMenu[8]={0x51,0x0F,0xB6,0x05,0x54,0x3A,0x09,0x01}, wGl[10]={0x81,0x3D,0xF4,0x1B,0x26,0x01,0x20,0x03,0,0}, wCell[2]={25,0}, nCell[2]={24,0};
    HMODULE me=0; char *q, a[64]; int idx[12], common, font; DWORD sz[12], o; BYTE n[10]; unsigned old=FN_CYCLE, neu=(unsigned)Cycle;
    if (done) return 1;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_PIN,(LPCSTR)&LoadPlugin,&me);
    GetModuleFileNameA(me,dir,MAX_PATH); if ((q=strrchr(dir,'\\'))) *q=0;
    lg("RemasterArabic 1.2");
    if (memcmp((void *)FN_SETFONT,wSet,10)||memcmp((void *)SITE_FONT0,w0,10)||memcmp((void *)SITE_GAP,wGap,2)||memcmp((void *)SITE_CL1,wCl,2)||memcmp((void *)SITE_CL2,wCl,2)||memcmp((void *)SITE_MENU,wMenu,8)||memcmp((void *)FN_GLYPH,wGl,10)||memcmp((void *)A_CELL2,wCell,2)||G(unsigned,A_CYCLE)!=FN_CYCLE) { lg("different game code, nothing installed"); return 0; }
    /* everything must be there before anything is changed */
    for (int i=0;i<10;i++) { snprintf(a,sizeof a,"message_%s_k.bin",T[i]); idx[i]=entry(a); snprintf(names[i],40,"message_%s_ar.bin",T[i]); sz[i]=size(names[i]); }
    idx[10]=common=entry("message_end0_k.bin"); strcpy(names[10],"message_common_ar.bin"); sz[10]=size(names[10]);
    idx[11]=font=entry("fontdata_kr.bin"); strcpy(names[11],"fontdata_ar.bin"); sz[11]=size(names[11]);
    for (int i=0;i<12;i++) if (idx[i]<0||!sz[i]) { lg("missing %s, nothing installed",names[i]); return 0; }
    if (!readFont(names[11],sz[11])) { lg("font file not readable, nothing installed"); return 0; }
    for (int i=0;i<12;i++) { unsigned e=A_FILES+12*idx[i]; VirtualProtect((void *)e,12,PAGE_READWRITE,&o); G(const char *,e)=names[i]; G(DWORD,e+4)=sz[i]; }
    { unsigned c=0xF000F000u|common, e=entry("message_end0_b.bin")|0xF000F000u; VirtualProtect((void *)A_TEXTS,4*7*14,PAGE_READWRITE,&o); G(unsigned,A_TEXTS+4*AR)=c; G(unsigned,A_TEXTS+4*(13*7+AR))=e; }
    stub=VirtualAlloc(0,128,MEM_COMMIT|MEM_RESERVE,PAGE_EXECUTE_READWRITE); if (!stub) return 0;
    { BYTE s[]={0x50,0x51,0x52,0xB8,0,0,0,0,0xFF,0xD0,0x5A,0x59,0x58,0xC3}; unsigned f=(unsigned)Font0; memcpy(s+4,&f,4); memcpy(stub,s,sizeof s); }
    { BYTE s[24]={0xB8}, *p=stub+32; unsigned f=(unsigned)Credit; int j; memcpy(s+1,&f,4); s[5]=0xFF; s[6]=0xD0; memcpy(s+7,wMenu,8); s[15]=0xE9; j=(int)(SITE_MENU+8-(unsigned)(p+20)); memcpy(s+16,&j,4); memcpy(p,s,20); }
    int r=(int)((unsigned)SetFont-(FN_SETFONT+5)); memset(n,0x90,10); n[0]=0xE9; memcpy(n+1,&r,4); put(FN_SETFONT,wSet,n,10);
    r=(int)((unsigned)stub-(SITE_FONT0+5)); n[0]=0xE8; memcpy(n+1,&r,4); memset(n+5,0x90,5); put(SITE_FONT0,w0,n,10);
    r=(int)((unsigned)stub+32-(SITE_MENU+5)); n[0]=0xE9; memcpy(n+1,&r,4); put(SITE_MENU,wMenu,n,8); put(A_CELL2,wCell,nCell,2);
    { BYTE *p=stub+96; memcpy(p,wGl,10); p[10]=0xE9; r=(int)(FN_GLYPH+10-(unsigned)(p+15)); memcpy(p+11,&r,4); glyphOld=(void *)p; r=(int)((unsigned)Glyph-(FN_GLYPH+5)); memset(n,0x90,10); n[0]=0xE9; memcpy(n+1,&r,4); put(FN_GLYPH,wGl,n,10); }
    put(SITE_GAP,wGap,nGap,2); put(SITE_CL1,wCl,nCl,2); put(SITE_CL2,wCl,nCl,2); put(A_CYCLE,&old,&neu,4);
    findMovies(); if (!saveScreen()) lg("load screen code differs, layout left alone"); done=1; lg("installed, Arabic movies %04x",haveMovie); return 1;
}
int __stdcall Update(void) { static char last=-1; char l=G(char,A_LANG); if (done) { movies(); keepFont(); }
    { static int tick; if (done && !fontTold && gameFont && ++tick%64==0) { if (!IsBadReadPtr(gameFont,fontSize) && memcmp(gameFont+32,fontCopy+32,fontSize-32)) { DWORD k=32; while (gameFont[k]==fontCopy[k]) k++; fontTold=1; lg("the game reused its font memory (from byte %lu of %lu), own copy in use",k,fontSize); } } } if (done && l!=last) { last=l; lg("language in use: %d",l); } return 0; }
int __stdcall UnloadPlugin(void) { return 1; }   /* stays until the game exits */
