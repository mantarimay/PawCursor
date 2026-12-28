# Per-user MSI and a portable ZIP from the identical allowlisted file set.
# WiX 3.14.1 binaries live outside the project. No publisher key is used here.
param(
    [Parameter(Mandatory=$true)][string]$Build,
    [Parameter(Mandatory=$true)][string]$OutDir,
    [Parameter(Mandatory=$true)][string]$Wix
)
$ErrorActionPreference='Stop'
$work=Join-Path $Build ('obj/setup-'+[guid]::NewGuid().ToString('N'))
$root=Join-Path $work 'PawCursor'
foreach($folder in @($OutDir,$work,$root,"$root/Content")){
    [void][IO.Directory]::CreateDirectory($folder)
}
foreach($name in @('PawCursor.exe','paw_packs.dll','paw_raster.dll','LICENSE','NOTICE.txt','Rust-THIRD-PARTY.txt')){
    Copy-Item -LiteralPath "$Build/$name" -Destination $root
}
foreach($name in @('animals','pocket','voices','portraits','effects')){
    Copy-Item -LiteralPath "$Build/Content/$name.pawbase" -Destination "$root/Content"
}
Copy-Item -LiteralPath "$PSScriptRoot/QuickStart.zh.txt" -Destination "$root/QuickStart.txt"
$fileVersion=[Diagnostics.FileVersionInfo]::GetVersionInfo("$root/PawCursor.exe")
$version=$fileVersion.ProductVersion
if($version -notmatch '^\d+\.\d+\.\d+$' -or $fileVersion.FileVersion -ne "$version.0"){throw 'A production version is required.'}
$stub="PawCursor-$version-Windows-x64"
$zip=Join-Path $OutDir 'PawCursor-win-x64.zip'
$msi=Join-Path $OutDir "$stub.msi"
function ConvertTo-RtfText([string]$Text) {
    $sb=[Text.StringBuilder]::new()
    foreach($v in $Text.ToCharArray()){
        if($v -eq [char]10){[void]$sb.Append('\par ')}
        elseif($v -eq [char]13){continue}
        elseif($v -in @([char]92,[char]123,[char]125)){[void]$sb.Append('\').Append($v)}
        elseif([int]$v -gt 126){[void]$sb.Append('\u').Append([int]$v).Append('?')}
        else{[void]$sb.Append($v)}
    }
    $sb.ToString()
}
$rtf='{\rtf1\ansi\deff0{\fonttbl{\f0\fswiss Segoe UI;}{\f1\fnil\fcharset134 Microsoft YaHei;}}\viewkind4\uc1\pard\f1\fs20\b '
$rtf+=ConvertTo-RtfText 'PawCursor  ·  Windows x64'
$rtf+='\b0\par '
$rtf+=ConvertTo-RtfText '仅为当前用户安装，沿用正式版的个人设置。请先从托盘退出正在运行的 PawCursor。程序默认每天检查更新，确认后才下载。'
$rtf+='\par\par\f0\fs18 '+(ConvertTo-RtfText ([IO.File]::ReadAllText("$root/LICENSE")))+ '\par\par\f1 '+(ConvertTo-RtfText ([IO.File]::ReadAllText("$root/NOTICE.txt")))+'}'
[IO.File]::WriteAllText("$work/license.rtf",$rtf,[Text.Encoding]::ASCII)
$templates=@(
    @('APPDIR','','0001'),@('CONTENT','Content','0002')
)
$components=''
$links=''
foreach($block in $templates){
    $id,$sub,$suffix=$block
    $dir=if($sub){Join-Path $root $sub}else{$root}
    $files=''
    foreach($f in Get-ChildItem -LiteralPath $dir -File|Sort-Object Name){
        $key=($id+'_'+$f.Name.Replace('-','_').Replace('.','_'))
        $files+='<File Id="'+$key+'" Name="'+$f.Name+'" Source="'+[Security.SecurityElement]::Escape($f.FullName)+'" />'
    }
    $components+='<DirectoryRef Id="'+$id+'"><Component Id="C'+$id+'" Guid="{b4528310-3943-4be0-8eb8-64ad9bce'+$suffix+'}" Win64="yes">'+$files+
        '<RegistryValue Root="HKCU" Key="Software\miniongk\PawCursor\Setup" Name="'+$id+'" Type="integer" Value="1" KeyPath="yes"/>'+
        '<RemoveFolder Id="R'+$id+'" Directory="'+$id+'" On="uninstall"/></Component></DirectoryRef>'
    $links+='<ComponentRef Id="C'+$id+'"/>'
}
$wxs=@'
<?xml version="1.0" encoding="utf-8"?>
<Wix xmlns="http://schemas.microsoft.com/wix/2006/wi">
 <Product Id="*" Name="PawCursor" Language="2052" Codepage="936" Version="@version@" Manufacturer="miniongk" UpgradeCode="{5960A9B2-8E75-4320-BC12-62C3599258CC}">
  <Package InstallerVersion="500" Compressed="yes" InstallScope="perUser" InstallPrivileges="limited" Platform="x64" SummaryCodepage="936"/>
  <MajorUpgrade DowngradeErrorMessage="已安装更新版本的 PawCursor。" AllowSameVersionUpgrades="no"/>
  <MediaTemplate EmbedCab="yes" CompressionLevel="high"/>
  <SetProperty Id="ROOTDRIVE" Value="[WindowsVolume]" Before="CostInitialize" Sequence="both">NOT ROOTDRIVE AND WindowsVolume</SetProperty>
  <Property Id="ARPPRODUCTICON" Value="PawStudio.ico" />
  <Property Id="ARPHELPLINK" Value="https://github.com/miniongk/PawCursor"/>
  <Icon Id="PawStudio.ico" SourceFile="@icon@"/>
  <Condition Message="PawCursor 需要 Windows 10 或 11 x64。">Installed OR VersionNT64</Condition>
  <Directory Id="TARGETDIR" Name="SourceDir">
   <Directory Id="DesktopFolder"/>
   <Directory Id="ProgramMenuFolder"/>
   <Directory Id="LocalAppDataFolder">
     <Directory Id="APPDIR" Name="PawCursorApp">
      <Directory Id="CONTENT" Name="Content" />
     </Directory>
   </Directory>
  </Directory>
  @components@
  <DirectoryRef Id="APPDIR">
   <Component Id="AppShortcuts" Guid="{120B2C1D-4C5A-4359-AC29-775908C77B5F}" Win64="yes">
    <RegistryValue Root="HKCU" Key="Software\miniongk\PawCursor\Setup" Name="Links" Type="integer" Value="1" KeyPath="yes"/>
    <Shortcut Id="DesktopApp" Directory="DesktopFolder" Name="PawCursor" WorkingDirectory="APPDIR" Target="[APPDIR]PawCursor.exe" Arguments="--studio" Icon="PawStudio.ico"/>
    <Shortcut Id="MenuApp" Directory="ProgramMenuFolder" Name="PawCursor" WorkingDirectory="APPDIR" Target="[APPDIR]PawCursor.exe" Arguments="--studio" Icon="PawStudio.ico"/>
   </Component>
  </DirectoryRef>
  <Feature Id="MainApp" Title="PawCursor" Level="1">
   @links@
   <ComponentRef Id="AppShortcuts"/>
  </Feature>
  <WixVariable Id="WixUILicenseRtf" Value="license.rtf"/>
  <UIRef Id="WixUI_Minimal"/>
 </Product>
</Wix>
'@
$wxs=$wxs.Replace('@version@',$version).Replace('@components@',$components).Replace('@links@',$links).Replace('@icon@',[Security.SecurityElement]::Escape([IO.Path]::GetFullPath("$PSScriptRoot/../../src/cat.ico")))
[IO.File]::WriteAllText("$work/paw.wxs",$wxs,[Text.UTF8Encoding]::new($false))
Push-Location -LiteralPath $work
try {
    & "$Wix/candle.exe" -nologo -arch x64 -out 'paw.wixobj' 'paw.wxs'
    if($LASTEXITCODE){throw 'WiX compilation failed'}
    & "$Wix/light.exe" -nologo -spdb -sice:ICE91 -ext WixUIExtension -cultures:zh-cn -out 'PawCursor.msi' 'paw.wixobj'
    if($LASTEXITCODE){throw 'WiX linking failed'}
    [IO.Compression.ZipFile]::CreateFromDirectory($root,"$work/PawCursor.zip",[IO.Compression.CompressionLevel]::Optimal,$true)
    Copy-Item -LiteralPath "$work/PawCursor.msi" -Destination $msi -Force
    Copy-Item -LiteralPath "$work/PawCursor.zip" -Destination $zip -Force
    $hashes=Get-FileHash -LiteralPath $msi,$zip
    $hashes|ForEach-Object { $_.Hash.ToLowerInvariant()+'  '+[IO.Path]::GetFileName($_.Path) }|Set-Content -LiteralPath (Join-Path $OutDir "$stub.sha256") -Encoding Ascii
    Write-Output "Source $root"
    Get-Item -LiteralPath $msi,$zip|Select-Object FullName,Length
}finally{Pop-Location}
