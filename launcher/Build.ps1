param([string] $OutputPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'Vencord Manager.exe'))

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $framework 'WPF'
$output = [IO.Path]::GetFullPath($OutputPath)
$references = @('WindowsBase', 'PresentationCore', 'PresentationFramework', 'UIAutomationTypes') |
    ForEach-Object { "/reference:$wpf\$_.dll" }

$sources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter *.cs | ForEach-Object FullName
$effects = Join-Path $PSScriptRoot 'Effects'
$effectResources = @("/resource:$effects\scene.html,Scene.html", "/resource:$effects\LICENSE.md,ReactBits.License")
foreach ($file in Get-ChildItem -LiteralPath "$effects\sdk" -File) {
    $effectResources += "/resource:$($file.FullName),$($file.Name)"
    if ($file.Name -like 'Microsoft.Web.WebView2.*.dll') { $references += "/reference:$($file.FullName)" }
}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
$compiled = Join-Path $scratch 'Vencord Manager.exe'
Push-Location -LiteralPath $scratch
try {
    & "$framework\csc.exe" /nologo /target:winexe /optimize+ "/out:$compiled" `
        "/reference:$framework\System.Xaml.dll" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Net.Http.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Web.Extensions.dll @references `
        "/win32icon:$PSScriptRoot\Launcher.ico" "/resource:$PSScriptRoot\Launcher.png,Launcher.png" `
        "/resource:$PSScriptRoot\Launcher.xaml,Launcher.xaml" @effectResources @sources
    if ($LASTEXITCODE -ne 0) { throw 'La compilation de Vencord.exe a échoué.' }
    node -e "require('node:fs').copyFileSync(process.argv[1], process.argv[2])" $compiled $output
    if ($LASTEXITCODE -ne 0) { throw 'La copie de Vencord.exe a échoué.' }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $compiled) { Remove-Item -LiteralPath $compiled }
    Remove-Item -LiteralPath $scratch
}
