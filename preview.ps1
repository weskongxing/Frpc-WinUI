$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$ProgressPreference='SilentlyContinue'
New-Item -ItemType Directory artifacts -Force | Out-Null
if(!(Test-Path artifacts/frp.zip)){Invoke-WebRequest https://github.com/fatedier/frp/releases/download/v0.72.1/frp_0.72.1_windows_amd64.zip -OutFile artifacts/frp.zip}
if((Get-FileHash artifacts/frp.zip).Hash -ne 'A84999C49C57A6A984B294B569B4432529A526D3772E213DA21EB8A2802F4E25'){throw "Unexpected frp archive"}
Expand-Archive artifacts/frp.zip artifacts/core -Force
foreach($flavor in 'Lite','Full'){
 $out="artifacts/$flavor-$([guid]::NewGuid())"
 $sc=($flavor -eq 'Full').ToString().ToLowerInvariant()
 dotnet publish src/App -p:Platform=x64 -c Release -r win-x64 --self-contained $sc "-p:WindowsAppSDKSelfContained=$sc" -p:PublishTrimmed=false -p:PublishReadyToRun=false -p:DebugType=None -o $out
 if($LASTEXITCODE){throw "publish failed"}
 dotnet publish src/Updater -c Release -r win-x64 --self-contained $sc -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o "$out/updater"
 if($LASTEXITCODE){throw "updater publish failed"}
 Set-Content "$out/edition.txt" $flavor
 Copy-Item artifacts/core/frp_0.72.1_windows_amd64/frpc.exe $out
 Copy-Item artifacts/core/frp_0.72.1_windows_amd64/LICENSE "$out/frp-LICENSE.txt"
 if(Test-Path "$out/data"){throw "Refusing to package user data"}
 $zip=Join-Path $PWD "artifacts/Frpc-WinUI-preview-x64-$flavor.zip"
 $stage="$zip.$([guid]::NewGuid()).tmp"
 [IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $out).Path,$stage)
 [IO.File]::Move($stage,$zip,$true)
}
