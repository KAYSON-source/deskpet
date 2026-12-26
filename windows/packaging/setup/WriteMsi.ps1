# 由 build-setup.ps1 在空白的临时目录中调用。只生成数据库，不注册产品。
param(
    [Parameter(Mandatory)] [string]$Payload,
    [Parameter(Mandatory)] [guid]$ProductCode,
    [Parameter(Mandatory)] [string]$Label,
    [Parameter(Mandatory)] [version]$Version
)
$ErrorActionPreference='Stop'
$dir=$PWD.Path
$app=$Payload
$msi="$dir/Tufty.msi"
$cab='payload.cab'
$product=$ProductCode.ToString('B').ToUpperInvariant()
$msiVersion=$Version.ToString(3)
if (Test-Path -LiteralPath $msi) { throw '输出目录已有安装数据库' }
function Invoke-MsiMethod($obj,[string]$method,[object[]]$vals){
  $obj.GetType().InvokeMember($method,'InvokeMethod',$null,$obj,$vals)
}
function Get-MsiField($obj,[string]$key,[object[]]$values){
  $obj.GetType().InvokeMember($key,'GetProperty',$null,$obj,$values)
}
function Set-MsiField($obj,[string]$key,[object[]]$values){
  $obj.GetType().InvokeMember($key,'SetProperty',$null,$obj,$values)
}
$wi=New-Object -ComObject WindowsInstaller.Installer
$db=Invoke-MsiMethod $wi OpenDatabase @($msi,[int]3)
function Add-MsiTable($table,$fields,$types,$keys,$rows){
  $lines=@($fields,$types,"$table|$keys")+$rows
  $records=foreach($line in $lines){$line.Replace('|', [string][char]9).Replace("!", "|")}
  [IO.File]::WriteAllLines("$dir/$table.idt",[string[]]$records,[Text.Encoding]::ASCII)
  try{Invoke-MsiMethod $db Import @($dir,"$table.idt")}catch{
    $err=Invoke-MsiMethod $wi LastErrorRecord @()
    if($null -ne $err){Get-MsiField $err FormatText @()}
    throw "$table $_"
  }
}
$upgrade='{3FBB533C-5E3E-47FA-8119-7BCA1B92059A}'

Add-MsiTable Property 'Property|Value' 's72|l0' Property @(
  "ProductCode|$product","UpgradeCode|$upgrade","ProductVersion|$msiVersion","ProductName|Tufty $Label",'Manufacturer|Tufty',
  'ProductLanguage|1033','SecureCustomProperties|PREVIOUSVERSIONS;NEWERVERSION','ARPNOMODIFY|1','ARPNOREPAIR|1',
  'MSIRESTARTMANAGERCONTROL|Disable','REBOOT|ReallySuppress')
Add-MsiTable Upgrade 'UpgradeCode|VersionMin|VersionMax|Language|Attributes|Remove|ActionProperty' 's38|S20|S20|S255|i4|S255|s72' 'UpgradeCode|VersionMin|VersionMax|Language|Attributes' @(
  "$upgrade||$msiVersion||0||PREVIOUSVERSIONS",
  "$upgrade|$msiVersion|||258||NEWERVERSION")
Add-MsiTable LaunchCondition 'Condition|Description' 's255|l255' Condition @(
  'Installed OR NOT NEWERVERSION|An equal or newer version of Tufty is already installed.',
  'Installed OR (VersionNT64 AND NOT ALLUSERS)|Tufty is a 64-bit, current-user package.')
# DesktopFolder、ProgramMenuFolder 均由 Windows Installer 按当前用户的系统路径解析。
$directories=@(
  'TARGETDIR||SourceDir','LocalAppDataFolder|TARGETDIR|.','Apps|LocalAppDataFolder|Programs','INSTALLDIR|Apps|Tufty',
  'ProgramMenuFolder|TARGETDIR|.','DesktopFolder|TARGETDIR|.','KO|INSTALLDIR|ko','ZH|INSTALLDIR|zh-Hans',
  'Models|INSTALLDIR|models','Face|Models|FACE~1!mediapipe-face','Net|Models|modnet','Notices|INSTALLDIR|THIRDP~1!ThirdParty')
$dirs=[ordered]@{'INSTALLDIR'='';'KO'='ko';'ZH'='zh-Hans';'Face'='models\mediapipe-face';'Net'='models\modnet';'Notices'='ThirdParty'}
$idx=0
foreach ($d in Get-ChildItem "$app/ThirdParty" -Directory | Sort-Object Name) {
    $idx++
    $directories+="Notice$idx|Notices|L$($idx.ToString('D6'))!$($d.Name)"
    $dirs["Notice$idx"]="ThirdParty\$($d.Name)"
}
Add-MsiTable Directory 'Directory|Directory_Parent|DefaultDir' 's72|S72|l255' Directory $directories
$comp=@();$reg=@();$features=@();$files=@()
$ddf=@('.OPTION EXPLICIT','.Set Cabinet=on','.Set Compress=on','.Set CompressionType=MSZIP','.Set MaxDiskSize=0','.Set MaxCabinetSize=0','.Set FolderSizeThreshold=0','.Set DiskDirectoryTemplate=.','.Set CabinetNameTemplate=payload.cab')
$i=0;$n=0
foreach($key in $dirs.Keys){
  $n++
  $comp+="C$key|{262365BA-496C-4B9D-8E7F-423C575591$($n.ToString("D2"))}|$key|260||R$key"
  $reg+="R$key|1|Software\Tufty\Installer|$key|$Version|C$key"
  $features+="Tufty|C$key"
  foreach($f in Get-ChildItem (Join-Path $app $dirs[$key]) -File|Sort-Object Name){
    $i++
    $id='F{0:D4}' -f $i
    if($f.Name -eq 'Tufty.exe'){$id='TuftyExe'}
    $short=('T{0:D6}' -f $i)+$f.Extension.Substring(0,[Math]::Min(4,$f.Extension.Length))
    $files+="$id|C$key|$short!$($f.Name)|$($f.Length)|||16384|$i"
    $ddf+=('"'+$f.FullName+'" '+$id)
  }
}
if($i -ne (Get-ChildItem $app -Recurse -File).Count){throw 'file count'}
Add-MsiTable Component 'Component|ComponentId|Directory_|Attributes|Condition|KeyPath' 's72|S38|s72|i2|S255|S72' Component $comp
Add-MsiTable Registry 'Registry|Root|Key|Name|Value|Component_' 's72|i2|l255|L255|L0|s72' Registry $reg
Add-MsiTable Feature 'Feature|Feature_Parent|Title|Description|Display|Level|Directory_|Attributes' 's38|S38|L64|L255|I2|i2|S72|i2' Feature @('Tufty||Tufty|Tufty Desktop Pet|1|1|INSTALLDIR|0')
Add-MsiTable FeatureComponents 'Feature_|Component_' 's38|s72' 'Feature_|Component_' $features
Add-MsiTable File 'File|Component_|FileName|FileSize|Version|Language|Attributes|Sequence' 's72|s72|l255|i4|S72|S20|I2|i2' File $files
Add-MsiTable Media 'DiskId|LastSequence|DiskPrompt|Cabinet|VolumeLabel|Source' 'i2|i4|L64|S255|S32|S72' DiskId @("1|$i||#$cab||")
Add-MsiTable Shortcut 'Shortcut|Directory_|Name|Component_|Target|Arguments|Description|Hotkey|Icon_|IconIndex|ShowCmd|WkDir|DisplayResourceDLL|DisplayResourceId|DescriptionResourceDLL|DescriptionResourceId' 's72|s72|l128|s72|s72|S255|L255|I2|S72|I2|I2|S72|S255|I2|S255|I2' Shortcut @(
    'StartTufty|ProgramMenuFolder|Tufty|CINSTALLDIR|[#TuftyExe]||Tufty||||1|INSTALLDIR||||',
    'DesktopTufty|DesktopFolder|Tufty|CINSTALLDIR|[#TuftyExe]||Tufty||||1|INSTALLDIR||||')
$actions=@('FindRelatedProducts||25','LaunchConditions||100','ValidateProductID||700','CostInitialize||800','FileCost||900','CostFinalize||1000','MigrateFeatureStates||1200','InstallValidate||1400','InstallInitialize||1500','RemoveExistingProducts|PREVIOUSVERSIONS|1510','ProcessComponents||1600','UnpublishFeatures||1800','RemoveShortcuts||3200','RemoveRegistryValues||2600','RemoveFiles||3500','InstallFiles||4000','CreateShortcuts||4500','WriteRegistryValues||5000','RegisterUser||6000','RegisterProduct||6100','PublishFeatures||6300','PublishProduct||6400','InstallFinalize||6600')
Add-MsiTable InstallExecuteSequence 'Action|Condition|Sequence' 's72|S255|I2' Action $actions
Add-MsiTable InstallUISequence 'Action|Condition|Sequence' 's72|S255|I2' Action @('FindRelatedProducts||25','LaunchConditions||100','CostInitialize||800','FileCost||900','CostFinalize||1000','ExecuteAction||1300')
if ($ddf -match '[^\x20-\x7e]') { throw 'MakeCab 的输入路径需为 ASCII，请使用英文打包目录' }
[IO.File]::WriteAllLines("$dir/files.ddf",[string[]]$ddf,[Text.Encoding]::ASCII)
& "$env:WINDIR/System32/makecab.exe" /F "$dir/files.ddf" > "$dir/cab.log"
if($LASTEXITCODE){Get-Content "$dir/cab.log" -Tail 4;throw 'cab'}
$rec=Invoke-MsiMethod $wi CreateRecord @(1)
Invoke-MsiMethod $rec SetStream @(1,"$dir\$cab")
$v=Invoke-MsiMethod $db OpenView @('INSERT INTO `_Streams` (`Name`,`Data`) VALUES (''payload.cab'', ?)')
Invoke-MsiMethod $v Execute @($rec)
Invoke-MsiMethod $v Close @()
$si=Get-MsiField $db SummaryInformation @(12)
Set-MsiField $si Property @(2,'Installation Database')
Set-MsiField $si Property @(3,"Tufty $Label")
Set-MsiField $si Property @(4,'Tufty')
Set-MsiField $si Property @(7,'x64;1033')
Set-MsiField $si Property @(9,[guid]::NewGuid().ToString('B').ToUpperInvariant())
Set-MsiField $si Property @(14,[int]500)
Set-MsiField $si Property @(15,[int]10)
Set-MsiField $si Property @(18,'Tufty')
Set-MsiField $si Property @(19,[int]2)
Invoke-MsiMethod $si Persist @()
Invoke-MsiMethod $db Commit @()
Get-Item $msi|Select-Object Name,Length
