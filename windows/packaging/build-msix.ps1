# 打 Tufty 的 App 包（MSIX，W8）：
#   powershell -ExecutionPolicy Bypass -File windows\packaging\build-msix.ps1            打包到 windows\out\
#   ... -Register                                                                        另外在这台电脑上「装」一份（要开开发者模式）
#   ... -IdentityName <商店给的> -Publisher "CN=<商店给的>" -PublisherDisplayName <你的名字>   上商店时用
#   ... -CertThumbprint <指纹>                                                          打好后用「当前用户\个人」里的这张证书签名，
#        签了名、证书在这台电脑的「受信任的人」里，双击 .msix 就能装（证书名要和 -Publisher 一样，默认 CN=TuftyLocalTest）
# 要用微软的打包工具 makeappx.exe、makepri.exe（Windows SDK 里的；或者 NuGet 上的 Microsoft.Windows.SDK.BuildTools 解开），
# 找的顺序：参数 -Tools → 环境变量 TUFTY_SDK_TOOLS → NuGet 缓存 → C:\Program Files (x86)\Windows Kits\10\bin
param(
  [string]$IdentityName = "Tufty.LocalTest",
  [string]$Publisher = "CN=TuftyLocalTest",
  [string]$PublisherDisplayName = "Tufty",
  [string]$Version = "",
  [string]$Tools = "",
  [switch]$Register,
  # 只给本机测试：加一个命令行名字（比如 tufty-localtest），用它启动才是「以包的身份」，能跑 --self-test-package
  [string]$TestAlias = "",
  [switch]$SkipPublish,
  # 签名用的证书指纹（Cert:\CurrentUser\My 里的）；空 = 不签名
  [string]$CertThumbprint = ""
)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$win = Resolve-Path "$here\.."
$repo = Resolve-Path "$win\.."
$out = Join-Path $win "out"
$layout = Join-Path $out "layout"

function Find-Tool([string]$exe) {
  $dirs = @()
  if ($Tools) { $dirs += $Tools }
  if ($env:TUFTY_SDK_TOOLS) { $dirs += $env:TUFTY_SDK_TOOLS }
  $dirs += Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64" -Directory -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | ForEach-Object FullName
  $dirs += Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64" -Directory -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | ForEach-Object FullName
  foreach ($d in $dirs) { if (Test-Path (Join-Path $d $exe)) { return (Join-Path $d $exe) } }
  throw "找不到 $exe（Windows SDK 的打包工具）。见本文件开头的说明"
}
$makeappx = Find-Tool "makeappx.exe"
$makepri = Find-Tool "makepri.exe"

# 版本：默认跟程序一样（Tufty.App 的版本，补成四段；商店要求最后一段是 0）
if (-not $Version) {
  [xml]$props = Get-Content "$win\src\Tufty.App\Tufty.App.csproj"
  $v = ($props.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ }) | Select-Object -First 1
  if (-not $v) { $v = "1.0.0" }
  $parts = @($v.Split('.')) + @('0', '0', '0')
  $Version = "$($parts[0]).$($parts[1]).$($parts[2]).0"
}

# 1. 程序：自带 .NET（商店装的电脑上不一定有 .NET 10）
if (-not $SkipPublish) {
  if (Test-Path $layout) { Remove-Item -Recurse -Force "${layout}" }
  dotnet publish "$win\src\Tufty.App\Tufty.App.csproj" -c Release -r win-x64 --self-contained true -p:SelfContained=true -o $layout -warnaserror
  if ($LASTEXITCODE -ne 0) { throw "编译没通过" }
  # 用不上的：编译时才用的 .lib、画图库的调试符号（96 MB）。自己的 .pdb 留着（崩溃记录里有行号）
  Get-ChildItem $layout -Filter *.lib | Remove-Item
  Get-ChildItem $layout -Filter libSkiaSharp.pdb | Remove-Item
}

# 2. 清单、图标
$m = Get-Content "$here\AppxManifest.xml" -Raw -Encoding UTF8
$m = $m.Replace('$IdentityName$', $IdentityName).Replace('$Publisher$', $Publisher).Replace('$PublisherDisplayName$', $PublisherDisplayName).Replace('$Version$', $Version)
$alias = ""
if ($TestAlias) { $alias = "        <uap3:Extension Category=`"windows.appExecutionAlias`" Executable=`"Tufty.exe`" EntryPoint=`"Windows.FullTrustApplication`"><uap3:AppExecutionAlias><desktop:ExecutionAlias xmlns:desktop=`"http://schemas.microsoft.com/appx/manifest/desktop/windows10`" Alias=`"$TestAlias.exe`" /></uap3:AppExecutionAlias></uap3:Extension>" }
$m = $m.Replace('<!--TestAlias-->', $alias)
[IO.File]::WriteAllText("$layout\AppxManifest.xml", $m, (New-Object Text.UTF8Encoding $false))
if (Test-Path "$layout\Assets") { Remove-Item -Recurse -Force "$layout\Assets" }
Copy-Item -Recurse "$here\Assets" "$layout\Assets"

# 3. 三种语言的说明、文件类型名：从共用文字表里取（有 @windows 的用它）
function Read-Text([string]$lang, [string]$key) {
  foreach ($f in Get-ChildItem "$repo\text\$lang\*.json") {
    $j = Get-Content $f.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
    $w = $j.PSObject.Properties["$key@windows"]
    if ($w) { return [string]$w.Value }
    $p = $j.PSObject.Properties[$key]
    if ($p) { return [string]$p.Value }
  }
  throw "文字表 $lang 里没有 $key"
}
$strings = Join-Path $out "strings"
if (Test-Path $strings) { Remove-Item -Recurse -Force "${strings}" }
foreach ($pair in @(@('zh-Hans', 'zh-CN'), @('en', 'en-US'), @('ko', 'ko-KR'))) {
  $dir = New-Item -ItemType Directory -Force "$strings\Strings\$($pair[1])"
  $rows = @{ AppDescription = (Read-Text $pair[0] 'settings.general.about.detail'); PetFileType = (Read-Text $pair[0] 'system.filetype.pet') }
  $xml = '<?xml version="1.0" encoding="utf-8"?><root>'
  foreach ($k in $rows.Keys) { $xml += "<data name=`"$k`" xml:space=`"preserve`"><value>$([Security.SecurityElement]::Escape($rows[$k]))</value></data>" }
  $xml += '</root>'
  [IO.File]::WriteAllText("$dir\Resources.resw", $xml, (New-Object Text.UTF8Encoding $false))
}
Copy-Item -Recurse -Force "$strings\Strings" "$layout\Strings"

# 4. resources.pri：系统按屏幕缩放、语言挑图和文字
$cfg = Join-Path $out "priconfig.xml"
& $makepri createconfig /cf $cfg /dq "zh-CN_en-US_ko-KR" /pv 10.0.0 /o | Out-Null
if ($LASTEXITCODE -ne 0) { throw "makepri createconfig 没成功" }
# 只打一个包：不按语言、缩放拆成几个文件（拆开是给商店分包用的，一个 .msix 里要整份）
[xml]$cx = Get-Content $cfg
$null = $cx.resources.RemoveChild($cx.resources.packaging)
$cx.Save($cfg)
Get-ChildItem $layout -Filter resources*.pri | Remove-Item
& $makepri new /pr $layout /cf $cfg /mn "$layout\AppxManifest.xml" /of "$layout\resources.pri" /o
if ($LASTEXITCODE -ne 0) { throw "makepri new 没成功" }
Remove-Item -Recurse -Force "$layout\Strings"

# 5. 打包
$msix = Join-Path $out "Tufty-$Version-x64.msix"
& $makeappx pack /d $layout /p $msix /o
if ($LASTEXITCODE -ne 0) { throw "makeappx pack 没成功" }
Write-Host "已打包：$msix（$([Math]::Round((Get-Item $msix).Length / 1MB)) MB）"

# 6. 签名（要双击安装就得签；没给指纹就不签）
if ($CertThumbprint) {
  $cert = Get-Item "Cert:\CurrentUser\My\$CertThumbprint" -ErrorAction SilentlyContinue
  if (-not $cert) { throw "当前用户的证书里找不到 $CertThumbprint" }
  if ($cert.Subject -ne $Publisher) { throw "证书是 $($cert.Subject)，包里写的发布者是 $Publisher：两个要一样才能装" }
  $signtool = Find-Tool "signtool.exe"
  & $signtool sign /fd SHA256 /sha1 $CertThumbprint /s My $msix
  if ($LASTEXITCODE -ne 0) { throw "signtool 签名没成功" }
  Write-Host "已签名：$($cert.Subject)"
}

# 7. 本机测试：直接从文件夹登记（要开开发者模式；包没签名也能装）
if ($Register) {
  Add-AppxPackage -Register "$layout\AppxManifest.xml" -ForceUpdateFromAnyVersion
  Write-Host "已在这台电脑上登记：$IdentityName"
}
