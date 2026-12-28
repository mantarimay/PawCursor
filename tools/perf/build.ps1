param([string]$Source='', [string]$Output='', [string]$Define='PAW_ANIMALS')
$ErrorActionPreference='Stop'
if (!$Source){$Source=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))}
if (!$Output){$Output=Join-Path $Source 'bin/perf'}
[void][IO.Directory]::CreateDirectory($Output)
Push-Location $Source
try {
    $cc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $resources=Get-ChildItem -Path '.\sounds\*.wav','.\tools\animals\sounds\pal-*.wav','.\assets\Shelf.png','.\assets\Parts.bin','.\assets\cat*.png','.\assets\brand\pawcursor-horizontal*.png','.\src\cat.ico' -File | ForEach-Object {"/resource:$($_.FullName),$($_.Name)"}
    $files=@('src\*.cs','src\Pocket\*.cs','tools\animals\*.cs','tools\animals\generated\AnimalBook.g.cs',"$PSScriptRoot\RuntimeBench.cs")
    & $cc /nologo /unsafe /codepage:65001 /optimize+ /platform:x64 /target:exe /main:RuntimeBench "/define:$Define" "/out:$Output\RuntimeBench.exe" @resources @files
    if($LASTEXITCODE){throw 'Benchmark compilation failed'}
} finally {Pop-Location}
