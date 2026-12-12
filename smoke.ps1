param([switch]$AutoStart,[switch]$Encrypted,[switch]$Navigation,[switch]$AppLock)
$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
Add-Type -AssemblyName UIAutomationClient
foreach($edition in 'Lite','Full'){
 $temp=Join-Path $PWD ("artifacts/测试 "+[guid]::NewGuid())
 [IO.Compression.ZipFile]::ExtractToDirectory("$PWD/artifacts/Frpc-WinUI-1.1.0-x64-$edition.zip",$temp)
 New-Item -ItemType Directory "$temp/data" | Out-Null
 '{"CloseTray":false,"Files":["data/test.toml"]}'|Set-Content "$temp/data/settings.json"
 $config=Get-Content "$temp/data/settings.json"|ConvertFrom-Json -AsHashtable
 $config.Auto=@('data/test.toml')
 if(!$AutoStart){$config.LaunchConnections=$false}
 $config|ConvertTo-Json|Set-Content "$temp/data/settings.json"
 if($Navigation){
    $config=Get-Content "$temp/data/settings.json"|ConvertFrom-Json -AsHashtable
    $config.Material=3
    $config.Accent=3308800
    $config.Theme=2
    $config|ConvertTo-Json|Set-Content "$temp/data/settings.json"
 }
 $srv=$null;$gui=$null;$client=$null
 $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
 try{
 $listener.Start()
 $port=$listener.LocalEndpoint.Port
 $secret=[guid]::NewGuid().ToString()
 $control=Get-Random -Minimum 25000 -Maximum 28000
 $forward=$control+3000
 "bindAddr='127.0.0.1'`nproxyBindAddr='127.0.0.1'`nbindPort=$control`nauth.token='$secret'"|Set-Content "$temp/server.toml"
 "serverAddr='127.0.0.1'`nserverPort=$control`nauth.token='$secret'`n[[proxies]]`nname='smoke'`ntype='tcp'`nlocalIP='127.0.0.1'`nlocalPort=$port`nremotePort=$forward"|Set-Content "$temp/data/test.toml"
 if($Encrypted){
    $vault ??= [Reflection.Assembly]::LoadFrom("$temp/FrpcWinUI.dll").GetType('FrpcWinUI.Vault')
    $salt=[Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
    $password=[guid]::NewGuid().ToString()
    $key=$vault::Derive($password,$salt).GetAwaiter().GetResult()
    $dataKey=[Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
    $payload=$vault::Seal($dataKey,[IO.File]::ReadAllText("$temp/data/test.toml"),'data/test.toml')
    [IO.File]::WriteAllBytes("$temp/data/master.bin",[byte[]]($salt+$vault::Seal($key,[Convert]::ToBase64String($dataKey),'master')))
    [IO.File]::WriteAllBytes("$temp/data/test.toml.vault",$payload)
    Remove-Item -LiteralPath "$temp/data/test.toml"
    $payload[20]=$payload[20] -bxor 1
    try{[void]$vault::Open($dataKey,$payload,'data/test.toml');throw 'tamper accepted'}catch [Security.Cryptography.CryptographicException]{}
 }
 if($AppLock){
    $vault ??= [Reflection.Assembly]::LoadFrom("$temp/FrpcWinUI.dll").GetType('FrpcWinUI.Vault')
    $gate=[guid]::NewGuid().ToString()
    $salt=[Security.Cryptography.RandomNumberGenerator]::GetBytes(16)
    $hash=$vault::Derive($gate,$salt).GetAwaiter().GetResult()
    [IO.File]::WriteAllBytes("$temp/data/app.lock",[byte[]]($salt+$hash))
 }
 $srv=Start-Process "$PWD/artifacts/core/frp_0.72.1_windows_amd64/frps.exe" -ArgumentList '-c server.toml' -WorkingDirectory $temp -WindowStyle Hidden -PassThru
 $gui=Start-Process "$temp/FrpcWinUI.exe" -WorkingDirectory $temp -PassThru
 Start-Sleep -Seconds 3
 $gui.Refresh()
 $deadline=[datetime]::UtcNow.AddSeconds(25)
 while(!$gui.HasExited -and $gui.MainWindowHandle -eq [IntPtr]::Zero -and [datetime]::UtcNow -lt $deadline){
    Start-Sleep -Milliseconds 250
    $gui.Refresh()
 }
 if($gui.MainWindowHandle -eq [IntPtr]::Zero){throw "$edition window unavailable, exit $($gui.ExitCode)"}
 "$edition $($gui.MainWindowTitle) exit $($gui.ExitCode)"
 $root=[Windows.Automation.AutomationElement]::FromHandle($gui.MainWindowHandle)
 function Invoke-TestControl($name){
 "click $name"
 $ctl=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$name))
 if(!$ctl){$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) | ForEach-Object {$_.Current.Name} | Select-Object -First 55; throw "Missing $name"}
 $ctl.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 }
 if($AppLock){
    $second=Start-Process "$temp/FrpcWinUI.exe" -WorkingDirectory $temp -PassThru
    if(!$second.WaitForExit(5000)){$second.Kill();throw 'Second instance persisted'}
    $field=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsPasswordProperty,$true))
    $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue('incorrect')
    Invoke-TestControl '解锁应用'
    Start-Sleep -Seconds 2
    $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($gate)
    Invoke-TestControl '解锁应用'
    Start-Sleep -Seconds 1
 }
 if($Encrypted){
    Invoke-TestControl '解锁'
    Start-Sleep -Milliseconds 800
    $field=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsPasswordProperty,$true))
    $field.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($password)
    $buttons=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'解锁'))
    $buttons[0].GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
    Start-Sleep -Seconds 2
 }
 if($Navigation){
    Invoke-TestControl '收起'
    Start-Sleep -Milliseconds 400
    Invoke-TestControl '展开'
    Start-Sleep -Milliseconds 400
    foreach($page in '隧道','代理','内核','日志','设置','首页'){
        $control=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$page))
        "Navigate $page"
        $control.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Start-Sleep -Milliseconds 650
        if($gui.HasExited){throw "Exited on $page"}
    }
 }
 if($gui.MainWindowTitle -ne 'Frpc WinUI'){throw 'Unexpected title'}
 if(!$AutoStart){Invoke-TestControl '一键启动'}
 Start-Sleep -Seconds 2
 $client=[Net.Sockets.TcpClient]::new('127.0.0.1',$forward)
 $client.GetStream().WriteByte(47)
 $a=$listener.AcceptTcpClientAsync()
 if(!$a.Wait(3000)){throw 'Timeout'}
 $a.Result.ReceiveTimeout=3000
 if($a.Result.GetStream().ReadByte() -ne 47){throw 'Mismatch'}
 $a.Result.GetStream().WriteByte(91)
 $client.ReceiveTimeout=3000
 if($client.GetStream().ReadByte() -ne 91){throw 'Reverse mismatch'}
 $a.Result.Dispose()
 Invoke-TestControl '停止'
 Start-Sleep -Milliseconds 800
 if(Get-ChildItem -LiteralPath "$temp/data" -Filter '.runtime-*' -Force){throw 'runtime leak'}
 "$edition PASS encrypted=$Encrypted"
 }finally{
 if($client){$client.Dispose()};$listener.Stop()
 if($gui -and !$gui.HasExited){[void]$gui.CloseMainWindow();if(!$gui.WaitForExit(3000)){$gui.Kill($true)}}
 if($srv -and !$srv.HasExited){$srv.Kill()}
 }
}
