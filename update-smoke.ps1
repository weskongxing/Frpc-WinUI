$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$work=Join-Path $PWD "artifacts/update-$([guid]::NewGuid())"
New-Item -Type Directory "$work/src/Updater","$work/stub" | Out-Null
Copy-Item src/Shared "$work/src/" -Recurse
Copy-Item src/Updater/*.cs,src/Updater/*.csproj "$work/src/Updater/"
$key=[Security.Cryptography.ECDsa]::Create([Security.Cryptography.ECCurve+NamedCurves]::nistP256)
$pub=[Convert]::ToBase64String($key.ExportSubjectPublicKeyInfo())
$trust="$work/src/Shared/Trust.cs"
((Get-Content $trust -Raw) -replace 'PublicKey = "[^"]*"',('PublicKey = "'+$pub+'"')) | Set-Content $trust
'<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>WinExe</OutputType><AssemblyName>FrpcWinUI</AssemblyName><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>' | Set-Content "$work/stub/stub.csproj"
'if(args.Length==2){if(File.Exists("fail.flag"))return 1;File.WriteAllText(Path.Combine("data","updates",args[1],"ready"),"ok");Thread.Sleep(2000);}else File.WriteAllText("restored.flag","ok");return 0;' | Set-Content "$work/stub/Program.cs"
dotnet publish "$work/stub" -o "$work/mock" -c Release
if($LASTEXITCODE){throw 'stub build failed'}
dotnet publish "$work/src/Updater" -o "$work/helper" -c Release
if($LASTEXITCODE){throw 'helper build failed'}
foreach($edition in 'Full','Lite'){
 foreach($fail in $false,$true){
    $root="$work/$edition-$fail"
    $job="$root/data/updates/$([guid]::NewGuid().ToString('N'))"
    New-Item -Type Directory $job,"$root/cores" | Out-Null
    Copy-Item "$work/helper/*" $job
    Copy-Item "$work/mock/*" $root
    'old' | Set-Content "$root/version.txt"
    foreach($file in 'frpc.exe','cloudflared.exe','cores/test','data/test'){'preserved'|Set-Content "$root/$file"}
    if($fail){'fail' | Set-Content "$root/fail.flag"}
    'new'|Set-Content "$work/mock/version.txt"
    'bundled'|Set-Content "$work/mock/frpc.exe"
    $edition|Set-Content "$work/mock/edition.txt"
    [IO.Compression.ZipFile]::CreateFromDirectory("$work/mock","$job/package.zip")
    $item=@{Flavor=$edition;Arch='x64';File="Frpc-WinUI-1.1.1-x64-$edition.zip";Sha256=(Get-FileHash "$job/package.zip").Hash;Size=(Get-Item "$job/package.zip").Length}
    @{Version='1.1.1';Packages=@($item)}|ConvertTo-Json -Depth 4|Set-Content "$job/manifest.json"
    $sig=$key.SignData([IO.File]::ReadAllBytes("$job/manifest.json"),[Security.Cryptography.HashAlgorithmName]::SHA256)
    [IO.File]::WriteAllBytes("$job/manifest.sig",$sig)
    $p=Start-Process "$job/Updater.exe" -ArgumentList "2147483646 $edition v1.1.1" -PassThru -WindowStyle Hidden -Wait
    if($p.ExitCode -ne [int]$fail){Get-Content "$job/failure.txt";throw 'exit status mismatch'}
    if($fail -and !(Test-Path "$root/restored.flag")){throw 'restart failed'}
    if((Get-Content "$root/version.txt") -ne $(if($fail){'old'}else{'new'})){throw 'wrong version'}
    foreach($file in 'frpc.exe','cloudflared.exe','cores/test','data/test'){if((Get-Content "$root/$file") -ne 'preserved'){throw 'data lost'}}
    "$edition rollback=$fail PASS"
 }
}
$key.Dispose()
