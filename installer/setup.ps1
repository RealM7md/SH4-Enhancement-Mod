# Silent Hill 4 Enhancement Mod - installer / uninstaller. The only download is Zealot's Camera Mod from its author's page,
# and only after the player says yes. Every changed file is backed up first.
param([ValidateSet('install','uninstall')][string]$Mode='install',[string]$Game='',[string]$Package='',[switch]$Quiet,[switch]$GetZealot)
$ErrorActionPreference='Stop'
$Here=Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Package) { $Package=Split-Path -Parent $Here }
$ZUrl='https://github.com/zealottormunds/sh4modloader/releases/download/1.0/Silent.Hill.4.-.Zealot.s.Camera.Mod.v1.2.rar'; $ZSha='dfce149a5e3da26e7bff760b5e5c52f283f03cbfd863a998bbf2c30f557b2e99'
$Packs=@('ArabicMedia','HDTextures-part1','HDTextures-part2','HDTextures-part3','HDTextures-part4','HDTextures-part5')
$Exe='SILENT HILL 4.exe'; $BK='SH4Enhancement_backup'
$H=@{ exe='1f846769ebc68f953bbe29936f9475b6f9facdef19abdeb404cf71c358f26833'; exeNew='7c149c619f2efb8347a77469e4ebf5c7d67a85dbf886feb57b1c6a46c712f9e6'
      d3d='4343428b4977a6145525ba12053c7b6188df2efbdc1c8e8136205d3a593be8fe'; kr='284a61647122301a71501e8f4d617ad984b4cfc9ea12bcdb6bce28af0ce7ddbf'
      loader='2fe5570b2089b3d47089e26a8196c2fcdea05b1d2cdad8d70243b2168a1aae62'; ots='83e0690be054fecb13802216f9f1f057f38e1eb2d201a77f7c81693a4ba7c280' }
function Say($t) { Write-Host $t }
function Box($t,$yesno) {
    if ($Quiet) { Write-Host $t; return $true }
    Add-Type -AssemblyName System.Windows.Forms
    $b='OK'; if ($yesno) { $b='YesNo' }
    $o=[Windows.Forms.MessageBoxOptions]::RtlReading -bor [Windows.Forms.MessageBoxOptions]::RightAlign
    $r=[Windows.Forms.MessageBox]::Show($t,'Silent Hill 4 Enhancement Mod',$b,'Information','Button1',$o)
    return ($r -ne 'No')
}
function Stop-With($ar,$en) { throw "$ar`r`n`r`n$en" }
function HashBytes([byte[]]$b) { $s=[Security.Cryptography.SHA256]::Create(); try { return ([BitConverter]::ToString($s.ComputeHash($b)) -replace '-','').ToLower() } finally { $s.Dispose() } }
function HashFile($p) {
    if (-not [IO.File]::Exists($p)) { return '' }
    $f=[IO.File]::OpenRead($p); $s=[Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($s.ComputeHash($f)) -replace '-','').ToLower() } finally { $f.Dispose(); $s.Dispose() }
}
function G($rel) { return [IO.Path]::Combine($script:Game,$rel) }
function B($rel) { return [IO.Path]::Combine($script:Game,$BK,'files',$rel) }
function MakeDir($p) { [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($p)) }
function Manifest { return [IO.Path]::Combine($script:Game,$BK,'manifest.txt') }
# one line per file, written before the file is touched: A = added, C = changed (original in the backup)
function Note($kind,$rel,$hash) { [IO.File]::AppendAllText((Manifest),"$kind|$hash|$rel`r`n") }
function Prepare($rel,$hash) {
    if ([IO.File]::Exists((G $rel))) { MakeDir (B $rel); [IO.File]::Copy((G $rel),(B $rel),$true); Note 'C' $rel $hash } else { Note 'A' $rel $hash; MakeDir (G $rel) }
}
function PutBytes($rel,[byte[]]$b) { $h=HashBytes $b; if ((HashFile (G $rel)) -eq $h) { return }; Prepare $rel $h; [IO.File]::WriteAllBytes((G $rel),$b) }
function PutFile($rel,$src) { Prepare $rel ''; if ($src -is [string]) { [IO.File]::Copy($src,(G $rel),$true) } else { [IO.Compression.ZipFileExtensions]::ExtractToFile($src,(G $rel),$true) } }
# the packs are read straight from their .zip files, next to Install.bat or in the folder above it
function FindPacks {
    Add-Type -AssemblyName System.IO.Compression.FileSystem; $missing=@()
    foreach ($n in $Packs) {
        $z=$null
        foreach ($d in $Package,[IO.Path]::GetDirectoryName($Package.TrimEnd('\'))) { if ($d -and -not $z) { $p=[IO.Path]::Combine($d,"SH4-Enhancement-Mod-1.0.0-$n.zip"); if ([IO.File]::Exists($p)) { $z=$p } } }
        if (-not $z) { $missing+="SH4-Enhancement-Mod-1.0.0-$n.zip"; continue }
        try { $script:Zips+=[IO.Compression.ZipFile]::OpenRead($z) } catch { Stop-With "الملف تالف أو لم يكتمل تحميله: $z" "Damaged or unfinished download: $z" }
    }
    if ($missing.Count -and -not (Box ("هذه الملحقات غير موجودة بجانب المثبّت:`r`n"+($missing -join "`r`n")+"`r`n`r`nبدونها تبقى الصور بدقتها الأصلية أو اللوحات والأفلام بالإنجليزية. هل تريد المتابعة بدونها؟`r`nPacks are missing. Install without them?") $true)) { Stop-With 'تم الإلغاء. لم يتغير أي ملف.' 'Cancelled. Nothing was changed.' }
}
function SetIni($rel,$pairs) {
    $l=[Text.Encoding]::GetEncoding(28591); $t=$l.GetString([IO.File]::ReadAllBytes((G $rel)))
    foreach ($p in $pairs) {
        $k=$p.Split('=')[0]; $re=New-Object Text.RegularExpressions.Regex ('(?m)^'+[regex]::Escape($k)+'=[^\r\n]*')
        if ($re.Matches($t).Count -ne 1) { Stop-With "الملف $rel ناقص السطر $k" "$rel has no single line for $k" }
        $t=$re.Replace($t,$p)
    }
    PutBytes $rel ($l.GetBytes($t))
}
function FindGame {
    $c=@()
    foreach ($k in 'HKLM:\SOFTWARE\WOW6432Node\GOG.com\Games\1141086411','HKLM:\SOFTWARE\GOG.com\Games\1141086411') { try { $c+=(Get-ItemProperty -LiteralPath $k -ErrorAction Stop).path } catch {} }
    foreach ($p in $c) { if ($p -and [IO.File]::Exists([IO.Path]::Combine($p,$Exe))) { if ($Quiet -or (Box "تم العثور على اللعبة هنا:`r`n$p`r`n`r`nهل هذا هو المجلد الصحيح؟" $true)) { return $p } } }
    if ($Quiet) { Stop-With 'مجلد اللعبة غير موجود' 'Game folder not found' }
    Add-Type -AssemblyName System.Windows.Forms; $d=New-Object Windows.Forms.FolderBrowserDialog; $d.Description='اختر مجلد Silent Hill 4 - Choose the Silent Hill 4 folder'
    if ($d.ShowDialog() -ne 'OK') { Stop-With 'تم الإلغاء. لم يتغير أي ملف.' 'Cancelled. Nothing was changed.' }
    return $d.SelectedPath
}
function Uninstall {
    $kept=@(); $m=Manifest
    if (-not [IO.File]::Exists($m)) { Stop-With 'المود غير مركّب في هذا المجلد بهذا المثبّت.' 'This installer has not installed the mod in this folder.' }
    $L=[IO.File]::ReadAllLines($m); [array]::Reverse($L)
    foreach ($x in $L) {
        if (-not $x) { continue }
        $k,$hash,$rel=$x.Split([char[]]'|',3); $now=G $rel
        if ($k -eq 'A') { if ([IO.File]::Exists($now)) { [IO.File]::Delete($now) }; continue }
        if (-not [IO.File]::Exists((B $rel))) { continue }
        # a program file that is no longer the one we wrote: a game update, leave it
        if ($hash -and $rel -match '\.(exe|dll)$' -and [IO.File]::Exists($now)) { $n=HashFile $now; if ($n -ne $hash -and $n -ne (HashFile (B $rel))) { $kept+=$rel; continue } }
        MakeDir $now; [IO.File]::Copy((B $rel),$now,$true)
    }
    foreach ($n in 'RemasterAim','RemasterArabic','RemasterPad','RemasterTex','Controls2D') { $p=G "plugins\$n.log"; if ([IO.File]::Exists($p)) { [IO.File]::Delete($p) } }
    foreach ($d in 'plugins\RemasterTexAr','plugins\RemasterTex','plugins\OTSMod','plugins') { $p=G $d; if ([IO.Directory]::Exists($p) -and [IO.Directory]::GetFileSystemEntries($p).Length -eq 0) { [IO.Directory]::Delete($p) } }
    if ($kept.Count -eq 0) { [IO.Directory]::Delete((G $BK),$true) } else { Say ('Left as they are (changed after install), originals stay in '+$BK+': '+($kept -join ', ')); [IO.File]::Delete($m) }
}
function FindZealot {
    $z=[IO.Path]::Combine($Package,'zealot'); $tmp=$null; $dirs=@($script:Game)
    if ([IO.Directory]::Exists($z)) {
        $dirs+=@($z)+@([IO.Directory]::GetDirectories($z,'*','AllDirectories'))
        foreach ($a in [IO.Directory]::GetFiles($z)) {
            if ($a -notmatch '\.(rar|zip|7z)$') { continue }
            $tar=[IO.Path]::Combine($env:SystemRoot,'System32\tar.exe'); if (-not [IO.File]::Exists($tar)) { continue }
            $tmp=[IO.Path]::Combine([IO.Path]::GetTempPath(),'sh4z_'+[guid]::NewGuid().ToString('N')); [void][IO.Directory]::CreateDirectory($tmp)
            $ErrorActionPreference='Continue'; & $tar -xf $a -C $tmp 2>$null | Out-Null; $ErrorActionPreference='Stop'
            $dirs+=@($tmp)+@([IO.Directory]::GetDirectories($tmp,'*','AllDirectories'))
        }
    }
    $r=$null
    foreach ($d in $dirs) {
        $a=[IO.Path]::Combine($d,'d3d8.dll'); $b=[IO.Path]::Combine($d,'plugins\OTSMod.dll'); $c=[IO.Path]::Combine($d,'plugins\OTSMod\config')
        if ([IO.File]::Exists($c) -and (HashFile $a) -eq $H.loader -and (HashFile $b) -eq $H.ots) { $r=@{ loader=[IO.File]::ReadAllBytes($a); ots=[IO.File]::ReadAllBytes($b); config=[IO.File]::ReadAllBytes($c) }; break }
    }
    if ($tmp) { [IO.Directory]::Delete($tmp,$true) }
    $saved=[IO.Path]::Combine($z,'Zealot_v1.2.rar')
    if (-not $r -and -not [IO.File]::Exists($saved) -and ($GetZealot -or (-not $Quiet -and (Box "المود يحتاج مود الكاميرا Zealot v1.2، وهو مود منفصل ومجاني.`r`nهل تريد تحميله الآن من صفحة صاحبه على GitHub؟ (0.5 ميجا)`r`n`r`nDownload Zealot's Camera Mod v1.2 from its author's GitHub page?" $true)))) {
        try {
            [Net.ServicePointManager]::SecurityProtocol=[Net.SecurityProtocolType]::Tls12; $b=(New-Object Net.WebClient).DownloadData($ZUrl)
            if ((HashBytes $b) -eq $ZSha) { MakeDir $saved; [IO.File]::WriteAllBytes($saved,$b); return (FindZealot) } else { Say 'The download is not the expected file, ignored.' }
        } catch { Say ('Download failed: '+$_.Exception.Message) }
    }
    if (-not $r) { Stop-With "ناقص مود الكاميرا Zealot v1.2.`r`nحمّله من: https://github.com/zealottormunds/sh4modloader/releases`r`nوضع الملف كما هو داخل مجلد zealot بجانب المثبّت، ثم شغّل Install.bat مرة ثانية.`r`nلو استمرت الرسالة فك ضغط الملف داخل مجلد zealot." 'Zealot Camera Mod v1.2 is missing. Download it and put the file in the zealot folder (unpack it there if this message stays).' }
    return $r
}
function Install {
    $files=[IO.Path]::Combine($Package,'files')
    $eh=HashFile (G $Exe)
    if ($eh -ne $H.exe -and $eh -ne $H.exeNew) { Stop-With 'نسخة اللعبة مختلفة. المود يعمل على نسخة GOG الحالية وبدون تعديل على ملف التشغيل. لم يتغير أي ملف.' 'Unsupported game version: the unmodified GOG executable is needed. Nothing was changed.' }
    if ((HashFile (G 'data\fontdata_kr.bin')) -ne $H.kr) { Stop-With 'ملف data\fontdata_kr.bin مختلف عن الأصل. أصلح اللعبة من GOG Galaxy ثم أعد المحاولة.' 'data\fontdata_kr.bin is not the original. Repair the game in GOG Galaxy and try again.' }
    FindPacks
    $z=FindZealot
    $again=[IO.File]::Exists((Manifest))
    if (-not $again) {
        $d=HashFile (G 'd3d8.dll')
        if ($d -ne $H.d3d -and -not ($d -eq $H.loader -and (HashFile (G 'ori_d3d8.dll')) -eq $H.d3d)) { Stop-With 'ملف d3d8.dll في مجلد اللعبة يخص مودًا آخر. أزله أو أصلح اللعبة من GOG Galaxy ثم أعد المحاولة.' 'd3d8.dll belongs to another mod. Remove it or repair the game first. Nothing was changed.' }
    }
    $list=@([IO.Directory]::GetFiles($files,'*','AllDirectories')); $size=0; foreach ($f in $list) { $size+=(New-Object IO.FileInfo $f).Length }
    $todo=@(foreach ($f in $list) { ,@($f.Substring($files.Length).TrimStart('\'),$f) })
    foreach ($q in $script:Zips) { foreach ($e in $q.Entries) { if ($e.FullName -match '^files/(plugins/RemasterTex(Ar)?/[0-9a-f]{16}\.dds|movie/a_\d\d\.pac)$') { $todo+=,@($e.FullName.Substring(6).Replace('/','\'),$e); $size+=$e.Length } } }
    $drive=New-Object IO.DriveInfo ([IO.Path]::GetPathRoot($script:Game)); if ($drive.AvailableFreeSpace -lt $size+200MB) { Stop-With 'لا توجد مساحة كافية على القرص.' 'Not enough free disk space.' }
    if ($again) { Say 'Removing the previous version first...'; Uninstall }
    try {
        [void][IO.Directory]::CreateDirectory((G $BK)); [IO.File]::WriteAllText((Manifest),'')
    } catch { Stop-With 'لا يمكن الكتابة في مجلد اللعبة. اضغط على Install.bat بالزر الأيمن واختر Run as administrator.' 'The game folder is not writable. Run Install.bat as administrator.' }
    try {
        if ((HashFile (G 'd3d8.dll')) -eq $H.d3d) { PutBytes 'ori_d3d8.dll' ([IO.File]::ReadAllBytes((G 'd3d8.dll'))) }
        PutBytes 'd3d8.dll' $z.loader
        PutBytes 'plugins\OTSMod.dll' $z.ots
        # camera defaults: on, better aim camera, sensitivity 170
        $c=[byte[]]$z.config.Clone(); $ascii=[Text.Encoding]::ASCII
        foreach ($v in @('ENAB',[BitConverter]::GetBytes([int]1)),@('EGMP',[BitConverter]::GetBytes([int]1)),@('CAST',[BitConverter]::GetBytes([single]170))) {
            $i=$ascii.GetString($c).IndexOf($v[0],[StringComparison]::Ordinal); if ($i -lt 0 -or $i+8 -gt $c.Length) { Stop-With 'إعدادات مود الكاميرا غير متوقعة.' 'Unexpected OTSMod config.' }
            [Array]::Copy($v[1],0,$c,$i+4,4)
        }
        PutBytes 'plugins\OTSMod\config' $c
        # three default settings inside the executable: head motion, first person movement, resolution
        $e=[IO.File]::ReadAllBytes((G $Exe))
        if ((HashBytes $e) -eq $H.exe) { $e[1851644]=0; $e[1851659]=1; $e[1851668]=5; if ((HashBytes $e) -ne $H.exeNew) { Stop-With 'فشل تجهيز ملف التشغيل.' 'Executable patch check failed.' }; PutBytes $Exe $e }
        SetIni 'input.ini' ([IO.File]::ReadAllLines([IO.Path]::Combine($Here,'pad.txt')) | Where-Object { $_ })
        SetIni 'dxcfg.ini' @('anisotropic=af_16x','antialiasing=msaa_8x')
        # Arabic font file: the game's own symbols from the player's copy + our Arabic letters
        $part=[IO.File]::ReadAllBytes([IO.Path]::Combine($Here,'arabic_font.part')); $kr=[IO.File]::ReadAllBytes((G 'data\fontdata_kr.bin'))
        $mid=[BitConverter]::ToInt32($part,12); $f=New-Object byte[] ($mid+$part.Length-32)
        [Array]::Copy($part,0,$f,0,32); [Array]::Copy($kr,32,$f,32,$mid-32); [Array]::Copy($part,32,$f,$mid,$part.Length-32); PutBytes 'data\fontdata_ar.bin' $f
        $n=0
        foreach ($p in $todo) { PutFile $p[0] $p[1]; $n++; if ($n%200 -eq 0) { Say "  $n / $($todo.Count)" } }
    } catch { $msg=$_.Exception.Message; Say 'Problem, putting everything back...'; Uninstall; Stop-With "حدث خطأ وتم إرجاع كل الملفات كما كانت.`r`n$msg" 'Something went wrong; all files were put back.' }
}
$script:Zips=@()
try {
    if (Get-Process | Where-Object { $_.ProcessName -eq 'SILENT HILL 4' }) { Stop-With 'اللعبة مفتوحة. أغلقها أولًا.' 'The game is running. Close it first.' }
    if (-not $Game) { $Game=FindGame }
    $Game=[IO.Path]::GetFullPath($Game).TrimEnd('\'); $script:Game=$Game
    if (-not [IO.File]::Exists((G $Exe))) { Stop-With 'هذا ليس مجلد Silent Hill 4.' 'This is not the Silent Hill 4 folder.' }
    if ($Mode -eq 'install') {
        Say 'Installing...'; Install
        [void](Box "تم التركيب بنجاح.`r`nللعربية: Settings ثم الصفحة الثالثة ثم Language.`r`nللإزالة: Uninstall.bat`r`n`r`nInstalled." $false)
    } else {
        if (Box "قبل الإزالة: إن كانت لغة اللعبة عربية فافتح اللعبة وأرجعها إلى English أولًا.`r`n`r`nهل تريد إزالة المود الآن؟`r`nRemove the mod now? (Switch the game to English first.)" $true) { Uninstall; [void](Box "تمت الإزالة ورجعت ملفات اللعبة كما كانت. ملفات الحفظ لم تُلمس.`r`n`r`nRemoved." $false) }
    }
    exit 0
} catch { [void](Box $_.Exception.Message $false); exit 1 } finally { foreach ($q in $script:Zips) { $q.Dispose() } }
