param([string]$UnityData='C:\Program Files\Unity\Hub\Editor\6000.6.8f1\Editor\Data',[string]$Assets="$PSScriptRoot\..")
$ErrorActionPreference='Stop'
$root="$Assets\Scenes\Scripts"
$net="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$cc=Get-ChildItem "$UnityData\DotNetSdk\sdk\*\Roslyn\bincore\csc.dll"|Select-Object -First 1
$out="$Assets\StreamingAssets\Server"
New-Item -ItemType Directory -Force $out|Out-Null
& "$UnityData\DotNetSdk\dotnet.exe" $cc.FullName /nologo /noconfig /nostdlib /target:exe /define:DEDICATED /optimize /deterministic "/out:$out\InfraktServer.exe" "/r:$net\mscorlib.dll" "/r:$net\System.dll" "/r:$net\System.Core.dll" "/r:$net\System.Web.Extensions.dll" "$PSScriptRoot\Host.cs" "$root\Classes\Seekers\Seekers.cs" "$root\Card.cs" "$root\Network\NetworkMessage.cs" "$root\Network\ServerGameState.cs" "$root\Network\GameServer.cs"
if($LASTEXITCODE){throw 'Server compilation failed'}
