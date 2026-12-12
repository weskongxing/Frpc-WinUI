param([switch]$Initialize,[string]$Directory,[string]$Version='1.0.0')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$name='Frpc-WinUI-Release-P256-v1'
$provider=[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider
if(![Security.Cryptography.CngKey]::Exists($name,$provider)){
 if(!$Initialize){throw 'Release key unavailable'}
 $params=[Security.Cryptography.CngKeyCreationParameters]::new()
 $params.Provider=$provider
 $params.ExportPolicy=[Security.Cryptography.CngExportPolicies]::None
 $params.KeyUsage=[Security.Cryptography.CngKeyUsages]::Signing
 $key=[Security.Cryptography.CngKey]::Create([Security.Cryptography.CngAlgorithm]::ECDsaP256,$name,$params)
}else{$key=[Security.Cryptography.CngKey]::Open($name,$provider)}
try{
 if($key.ExportPolicy -ne 0 -or $key.IsMachineKey){throw 'Unsafe key policy'}
 $signer=[Security.Cryptography.ECDsaCng]::new($key)
 $pub=[Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo())
 try{[void]$signer.ExportPkcs8PrivateKey();throw 'Unexpected export permission'}catch [Security.Cryptography.CryptographicException]{'Private export blocked'}
 $trust=Get-Content src/Shared/Trust.cs -Raw
 $expected='PublicKey = "'+$pub+'"'
 if($Initialize -and $trust.Contains('PublicKey = ""')){
    $trust=$trust.Replace('PublicKey = ""',$expected)
    Set-Content src/Shared/Trust.cs $trust
 }
 if(!$trust.Contains($expected)){throw 'Pinned public key mismatch'}
 $test=[Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
 $hash=[Security.Cryptography.HashAlgorithmName]::SHA256
 if(!$signer.VerifyData($test,$signer.SignData($test,$hash),$hash)){throw 'Self check failed'}
 'Current-user signing key verified'
 if(!$Directory){return}
 if($Version -notmatch '^\d+\.\d+\.\d+$'){throw 'Invalid version'}
 $items=foreach($edition in 'Lite','Full'){
    $file="Frpc-WinUI-$Version-x64-$edition.zip"
    $path=Join-Path $Directory $file
    $zip=[IO.Compression.ZipFile]::OpenRead($path)
    try{
       if(!$zip.GetEntry('frpc.exe') -or !$zip.GetEntry('FrpcWinUI.exe') -or !$zip.GetEntry('updater/Updater.exe') -or ($zip.Entries.FullName -match '^(data/|cores/|cloudflared.exe$)')){throw 'Invalid package contents'}
       $reader=[IO.StreamReader]::new($zip.GetEntry('edition.txt').Open())
       try{if($reader.ReadToEnd().Trim() -ne $edition){throw 'Edition mismatch'}}finally{$reader.Dispose()}
    }finally{$zip.Dispose()}
    @{Flavor=$edition;Arch='x64';File=$file;Sha256=(Get-FileHash $path).Hash;Size=(Get-Item $path).Length}
 }
 @{Version=$Version;Packages=$items}|ConvertTo-Json -Depth 4|Set-Content "$Directory/manifest.json" -Encoding utf8NoBOM
 $data=[IO.File]::ReadAllBytes("$Directory/manifest.json")
 [IO.File]::WriteAllBytes("$Directory/manifest.sig",$signer.SignData($data,$hash))
}finally{if($signer){$signer.Dispose()};$key.Dispose()}
