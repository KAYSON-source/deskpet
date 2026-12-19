# 当前用户 EXE 安装器。输入为已核验的完整便携目录，含 models 和 ThirdParty。
# 用 pwsh 执行，输出到仓库外的新目录。每次升级递增文件版本的前三段并指定新 ProductCode。
param(
    [Parameter(Mandatory)] [string]$Payload,
    [Parameter(Mandatory)] [string]$OutputDirectory,
    [Parameter(Mandatory)] [guid]$ProductCode
)
$ErrorActionPreference = 'Stop'
$app = (Resolve-Path -LiteralPath $Payload).Path
$folder = [IO.Path]::GetFullPath($OutputDirectory, $PWD.Path)
if (Test-Path -LiteralPath $folder) { throw '请使用新的输出目录' }
$info = (Get-Item -LiteralPath "$app/Tufty.exe").VersionInfo
$version = [version]$info.FileVersion
$label = $info.ProductVersion.Split('+')[0]
if ($label -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(-[a-zA-Z0-9.-]+)?$') { throw '无效产品版本' }
if ($version.ToString(3) -ne $label.Split('-')[0]) { throw '文件版本和产品版本不一致' }
foreach ($relative in 'coreclr.dll','Tufty.dll','ThirdParty/NOTICE.txt','models/modnet/model.onnx',
    'models/mediapipe-face/face_detector.onnx','models/mediapipe-face/face_landmarks_detector.onnx') {
    if (!(Test-Path -LiteralPath "$app/$relative" -PathType Leaf)) { throw "缺少 $relative" }
}
$dir = (New-Item -Type Directory "$folder/build").FullName
$msi = Join-Path $dir 'Tufty.msi'
$installer = Join-Path $folder "Tufty-$label-Windows-x64-Setup.exe"
Push-Location -LiteralPath $dir
try {
    # 单独进程写 MSI，关闭数据库后再嵌入启动器。
    & pwsh -NoProfile -File "$PSScriptRoot/setup/WriteMsi.ps1" -Payload $app -ProductCode $ProductCode -Label $label -Version $version
    if ($LASTEXITCODE) { throw '生成 MSI 失败' }
    $hash = (Get-FileHash -LiteralPath $msi -Algorithm SHA256).Hash
    $source = (Get-Content "$PSScriptRoot/setup/Setup.cs" -Raw).Replace('MSIHASH',$hash).Replace('VERSION_LABEL',$label).Replace('FILE_VERSION',$version.ToString())
    $source | Set-Content Setup.cs -Encoding utf8BOM
    (Get-Content "$PSScriptRoot/setup/setup.manifest" -Raw).Replace('FILE_VERSION',$version.ToString()) | Set-Content setup.manifest -Encoding utf8
    & "$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /reference:System.Windows.Forms.dll "/win32icon:$PSScriptRoot\Tufty.ico" /win32manifest:setup.manifest '/resource:Tufty.msi,Tufty.msi' "/out:$installer" Setup.cs
    if ($LASTEXITCODE) { throw '生成 EXE 失败' }
    Get-FileHash -LiteralPath $installer
} finally {
    Pop-Location
}
