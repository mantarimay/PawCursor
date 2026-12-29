param([string]$Output='',[switch]$SkipBuild)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if(!$Output){$Output=Join-Path $repo 'bin/runtime'}
$dest=[IO.Path]::GetFullPath($Output)
if(!$SkipBuild){& "$repo/tools/runtime/build.ps1" -Output $dest -Offline}
Push-Location $repo
try {
    # Compile a separate test program. Only this binary trusts the two
    # disposable in-memory keys. Never replace trust files in the checkout.
    $compiler="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $files=@(Get-ChildItem -Path 'src/*.cs','src/Pocket/*.cs','tools/animals/*.cs' -File |
        Where-Object { $_.Name -notin @('CompanionTrust.cs','UpdateTrust.cs') } |
        ForEach-Object { $_.FullName })
    $files+=@("$dest\obj\AnimalBook.g.cs","$dest\obj\MediaIndex.g.cs","$dest\obj\PackRuntime.g.cs",
        "$repo\tools\animals\tests\Panel.cs","$repo\tools\runtime\checks\RuntimeChecks.cs",
        "$PSScriptRoot\PatternChecks.cs","$PSScriptRoot\SealPattern.cs")
    $resources=@(Get-ChildItem -Path 'assets/brand/pawcursor-horizontal*.png','src/cat.ico' -File |
        ForEach-Object {"/resource:$($_.FullName),$($_.Name)"})
    $defines='PAW_ANIMALS;PAW_PACKS;PAW_SPLIT;PAW_RELEASE_CHANNEL;PAW_RUST;PATTERN_CHECKS'
    & $compiler /nologo /unsafe /platform:x64 /optimize+ /codepage:65001 "/define:$defines" /main:PatternChecks "/out:$dest\PatternChecks.exe" @files @resources
    if($LASTEXITCODE){throw 'Pattern checks compilation failed'}
    $run=Join-Path $dest ("patterns-"+[guid]::NewGuid().ToString('N'))
    & "$dest\PatternChecks.exe" "$PSScriptRoot\siamese.txt" $run
    if($LASTEXITCODE){throw 'Pattern checks failed'}
}finally{ Pop-Location }
