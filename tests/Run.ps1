param([string] $Executable, [switch] $SkipEffects)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$parent = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
$scratch = Join-Path $parent ('vcmqa-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
New-Item -ItemType Directory -Path $scratch | Out-Null

try {
    if ($Executable) {
        $binary = (Resolve-Path -LiteralPath $Executable).ProviderPath
    } else {
        $binary = Join-Path $scratch 'Vencord Manager.exe'
        & (Join-Path $root 'launcher\Build.ps1') -OutputPath $binary
    }

    $stub = Join-Path $scratch 'DiscordFixture.exe'
    $harness = Join-Path $scratch 'SmokeTests.exe'
    & $compiler /nologo "/out:$stub" (Join-Path $PSScriptRoot 'DiscordFixture.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation du faux client Discord.' }

    $references = @('WindowsBase', 'PresentationCore', 'PresentationFramework') |
        ForEach-Object { "/reference:$framework\WPF\$_.dll" }
    & $compiler /nologo "/out:$harness" "/reference:$framework\System.Xaml.dll" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll @references (Join-Path $PSScriptRoot 'SmokeTests.cs') (Join-Path $PSScriptRoot 'TextFit.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation des tests.' }

    & $harness $binary $scratch $stub
    if ($LASTEXITCODE -ne 0) { throw 'Un test a échoué.' }
    Write-Host 'Les quatre scénarios sont passés.'

    if ($SkipEffects) {
        Write-Host 'Test des effets ignoré (-SkipEffects).'
    } else {
        # Needs the Microsoft Edge WebView2 runtime. Opens a small window for about 30 seconds.
        $effects = Join-Path $scratch 'EffectsTest.exe'
        & $compiler /nologo "/out:$effects" "/reference:$framework\System.Xaml.dll" /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll @references (Join-Path $PSScriptRoot 'EffectsTest.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation du test des effets.' }
        & $effects $binary
        if ($LASTEXITCODE -ne 0) { throw 'Le test des fonds de console a échoué.' }
        & $effects $binary --titles
        if ($LASTEXITCODE -ne 0) { throw 'Le test des titres animés a échoué.' }
        Write-Host 'Les fonds de console et les titres animés sont affichés.'
    }
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).ProviderPath
    if ((Split-Path -Parent $resolved) -eq $parent -and (Split-Path -Leaf $resolved) -match '^vcmqa-[a-f0-9]{12}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
