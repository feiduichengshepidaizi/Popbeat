param([string]$OutputFile="Popbeat.exe",[string]$TestFile="")
$ErrorActionPreference="Stop"
$framework="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Push-Location $PSScriptRoot
try {
    $argList=@("/nologo","/platform:x64","/optimize+","/codepage:65001","/out:$OutputFile",
      "/win32icon:pop.ico","/win32manifest:pop.manifest","/resource:Panel.xaml,Panel.xaml",
      "/resource:icon128.png,brand","/resource:pop.ico,appicon","/r:System.Xaml.dll",
      "/r:$framework\WPF\PresentationFramework.dll","/r:$framework\WPF\PresentationCore.dll",
      "/r:$framework\WPF\WindowsBase.dll","/r:System.Windows.Forms.dll","/r:System.Drawing.dll",
      "/r:$framework\WPF\UIAutomationClient.dll","/r:$framework\WPF\UIAutomationTypes.dll")
    $argList+="/resource:Guide.xaml,Guide.xaml"
    $argList+="/resource:Blep.png,Blep.png"
    $argList+=@("/resource:tab.html,tab.html","/resource:tab.js,tab.js","/resource:..\addon\meter.js,meter.js")
    $worklet=Join-Path $PSScriptRoot ("meter-"+[guid]::NewGuid().ToString('N')+".tmp")
    [IO.File]::WriteAllText($worklet,([IO.File]::ReadAllText((Resolve-Path '..\addon\meter.js'))+"`n"+[IO.File]::ReadAllText((Resolve-Path 'pulse.js'))),[Text.UTF8Encoding]::new($false))
    $argList+="/resource:$worklet,pulse.js"
    foreach ($file in Get-ChildItem -LiteralPath '..\addon' -File) {
        if ($file.Extension -in '.json','.js','.png','.html','.txt') {
            $argList+="/resource:$($file.FullName),edge.$($file.Name)"
        }
    }
    if($TestFile){$argList+=@("/target:exe","/main:Popbeat.Tests",$TestFile)}
    else{$argList+="/target:winexe"}
    & "$framework\csc.exe" @argList *.cs
    if($LASTEXITCODE -ne 0){throw "Build failed"}
} finally {
    if ($worklet -and (Test-Path -LiteralPath $worklet)) {Remove-Item -LiteralPath $worklet}
    Pop-Location
}
