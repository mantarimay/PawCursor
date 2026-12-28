param([Parameter(Mandatory=$true)][string]$Folder,[int]$Frames=360,[int]$Rounds=4,[string[]]$Cases=@('reference','engine'),[string]$Label='paired',[switch]$HostOnly)
$ErrorActionPreference='Stop'
$work=Join-Path $Folder $Label
[void][IO.Directory]::CreateDirectory($work)
foreach($pass in 1..$Rounds){
    $order=[string[]]$Cases.Clone()
    if($pass % 2 -eq 0){[array]::Reverse($order)}
    foreach($kind in $order){
        $program=Join-Path $Folder "$kind/RuntimeBench.exe"
        if(!(Test-Path -LiteralPath $program)){throw "Missing $program"}
        $start=Get-Date
        foreach($type in @('actor','host')){
            if($HostOnly -and $type -eq 'actor'){continue}
            $params=if($type -eq 'host'){@('--host',$Frames)}else{@($Frames)}
            $out=Join-Path $work "$kind-$pass-$type.csv"
            & $program @params | Set-Content -LiteralPath $out -Encoding Ascii
            if($LASTEXITCODE){throw "Failed $kind $type $pass"}
            $data=Import-Csv -LiteralPath $out
            if($data.Count -ne $(if($type -eq 'actor'){24}else{6})){throw "Row count error $out"}
        }
        Write-Output ("{0}  round {1}  {2}  {3:F1} s" -f (Get-Date -Format 'HH:mm:ss'),$pass,$kind,((Get-Date)-$start).TotalSeconds)
    }
}
