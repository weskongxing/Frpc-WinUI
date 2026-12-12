$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$dir=Join-Path $PWD "artifacts/formats-$([guid]::NewGuid())"
[IO.Compression.ZipFile]::ExtractToDirectory("$PWD/artifacts/Frpc-WinUI-preview-x64-Lite.zip",$dir)
$asm=[Reflection.Assembly]::LoadFrom("$dir/FrpcWinUI.dll")
$cls=$asm.GetType('FrpcWinUI.MainPage',$true)
$flags=[Reflection.BindingFlags]'NonPublic,Static'
$model=$cls.GetMethod('Model',$flags)
$convert=$cls.GetMethod('ToToml',$flags)
$toml="serverAddr='127.0.0.1'`nserverPort=7000`n[[proxies]]`nname='测试'`ntype='tcp'`nlocalIP='127.0.0.1'`nlocalPort=8080`nremotePort=8081"
$yaml="serverAddr: '127.0.0.1'`nserverPort: 7000`nproxies:`n  - name: 测试`n    type: tcp`n    localIP: '127.0.0.1'`n    localPort: 8080`n    remotePort: 8081"
$json='{"serverAddr":"127.0.0.1","serverPort":7000,"proxies":[{"name":"测试","type":"tcp","localIP":"127.0.0.1","localPort":8080,"remotePort":8081}]}'
$ref=[Text.Json.Nodes.JsonNode]::Parse($json)
foreach($ext in 'toml','yaml','json'){
  $raw=Get-Variable $ext -ValueOnly
  $obj=$model.Invoke($null,@("case.$ext",[string]$raw))
  if(![Text.Json.Nodes.JsonNode]::DeepEquals($ref,$obj)){throw "wrong input model $ext $($obj.ToJsonString())"}
  $table=$convert.Invoke($null,[object[]](,$obj))
  $text=[Tomlyn.Toml]::FromModel($table,$null)
  $again=$model.Invoke($null,@('out.toml',$text))
  if(![Text.Json.Nodes.JsonNode]::DeepEquals($ref,$again)){throw "wrong output $ext"}
  [IO.File]::WriteAllText("$dir/out.toml",$text)
  & "$dir/frpc.exe" verify -c "$dir/out.toml"
  if($LASTEXITCODE){throw "frpc verify failed $ext"}
  "$ext PASS"
}
