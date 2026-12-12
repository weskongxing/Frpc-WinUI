$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
Add-Type -AssemblyName UIAutomationClient
foreach($edition in 'Lite','Full'){
 $temp=Join-Path $PWD ("artifacts/测试 "+[guid]::NewGuid())
 [IO.Compression.ZipFile]::ExtractToDirectory("$PWD/artifacts/Frpc-WinUI-preview-x64-$edition.zip",$temp)
 New-Item -ItemType Directory "$temp/data" | Out-Null
 '{"CloseTray":false,"Files":["data/test.toml"]}'|Set-Content "$temp/data/settings.json"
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
 $srv=Start-Process "$PWD/artifacts/core/frp_0.72.1_windows_amd64/frps.exe" -ArgumentList '-c server.toml' -WorkingDirectory $temp -WindowStyle Hidden -PassThru
 $gui=Start-Process "$temp/FrpcWinUI.exe" -WorkingDirectory $temp -PassThru
 Start-Sleep -Seconds 3
 $gui.Refresh()
 "$edition $($gui.MainWindowTitle) exit $($gui.ExitCode)"
 $root=[Windows.Automation.AutomationElement]::FromHandle($gui.MainWindowHandle)
 function Invoke-TestControl($name){
 $ctl=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$name))
 $ctl.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke()
 }
 Invoke-TestControl '全部启动'
 Start-Sleep -Seconds 2
 $client=[Net.Sockets.TcpClient]::new('127.0.0.1',$forward)
 $client.GetStream().WriteByte(47)
 $a=$listener.AcceptTcpClientAsync()
 if(!$a.Wait(3000)){throw 'Timeout'}
 $a.Result.ReceiveTimeout=3000
 if($a.Result.GetStream().ReadByte() -ne 47){throw 'Mismatch'}
 $a.Result.Dispose()
 Invoke-TestControl '全部停止'
 "$edition PASS"
 }finally{
 if($client){$client.Dispose()};$listener.Stop()
 if($gui -and !$gui.HasExited){[void]$gui.CloseMainWindow();if(!$gui.WaitForExit(3000)){$gui.Kill($true)}}
 if($srv -and !$srv.HasExited){$srv.Kill()}
 }
}
