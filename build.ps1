# Builds hand.exe with the C# compiler that is already part of Windows. Installs nothing.
$d = Split-Path -Parent $MyInvocation.MyCommand.Path
$f = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
if (Test-Path "$d\hand.exe") { & "$d\hand.exe" quit }
Start-Sleep -Milliseconds 300
& "$f\csc.exe" /nologo /optimize /platform:x64 /codepage:65001 /out:"$d\hand.exe" /r:"$f\WPF\UIAutomationClient.dll" /r:"$f\WPF\UIAutomationTypes.dll" /r:"$f\WPF\WindowsBase.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:Microsoft.CSharp.dll "$d\src\Rules.cs" "$d\src\Win.cs" "$d\src\Eye.cs" "$d\src\Touch.cs" "$d\src\Hand.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
& "$d\hand.exe" --test

