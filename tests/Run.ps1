param([string] $Executable, [switch] $SkipEffects, [switch] $InstallerOnly, [switch] $UpdateOnly, [switch] $EffectsOnly, [switch] $PatchOnly, [switch] $DiscordOnly, [switch] $AuditOnly, [switch] $MotionOnly)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$references = @('WindowsBase', 'PresentationCore', 'PresentationFramework') |
    ForEach-Object { "/reference:$framework\WPF\$_.dll" }
$parent = (Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).ProviderPath
$scratch = Join-Path $parent ('vcmqa-' + [guid]::NewGuid().ToString('N').Substring(0, 12))
$previousEffectsData = $env:VCM_EFFECTS_TEST_DATA
New-Item -ItemType Directory -Path $scratch | Out-Null

try {
    if ($Executable) {
        $binary = (Resolve-Path -LiteralPath $Executable).ProviderPath
    } else {
        $binary = Join-Path $scratch 'Vencord Manager.exe'
        & (Join-Path $root 'launcher\Build.ps1') -OutputPath $binary
    }

    if (-not $EffectsOnly -and -not $MotionOnly) {
        $stub = Join-Path $scratch 'DiscordFixture.exe'
        $harness = Join-Path $scratch 'SmokeTests.exe'
        & $compiler /nologo "/out:$stub" "/reference:$framework\System.Xaml.dll" @references (Join-Path $PSScriptRoot 'DiscordFixture.cs') (Join-Path $PSScriptRoot 'FixtureAsar.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation du faux client Discord.' }

        & $compiler /nologo "/out:$harness" "/reference:$framework\System.Xaml.dll" /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll /reference:System.Net.Http.dll @references (Join-Path $PSScriptRoot 'SmokeTests.cs') (Join-Path $PSScriptRoot 'TextFit.cs') (Join-Path $PSScriptRoot 'InstallerTrustTests.cs') (Join-Path $PSScriptRoot 'UpdateCleanupTests.cs') (Join-Path $PSScriptRoot 'FixtureAsar.cs') (Join-Path $PSScriptRoot 'DiscordPatchTests.cs') (Join-Path $PSScriptRoot 'DiscordLifecycleTests.cs') (Join-Path $PSScriptRoot 'AuditCases.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation des tests.' }

        if ($AuditOnly) {
            & $harness $binary $scratch $stub --audit-only
            if ($LASTEXITCODE -ne 0) { throw 'Un test ciblé de l''audit a échoué.' }
            return
        }
        if ($DiscordOnly) {
            & $harness $binary $scratch $stub --discord-only
            if ($LASTEXITCODE -ne 0) { throw 'Un test de détection ou de relance Discord a échoué.' }
            return
        }
        if ($PatchOnly) {
            & $harness $binary $scratch $stub --patch-only
            if ($LASTEXITCODE -ne 0) { throw 'Un test de récupération Discord a échoué.' }
            return
        }
        if ($InstallerOnly) {
            & $harness $binary $scratch $stub --installer-only
            if ($LASTEXITCODE -ne 0) { throw 'Un test du CLI a échoué.' }
            return
        }
        if ($UpdateOnly) {
            & $harness $binary $scratch $stub --update-only
            if ($LASTEXITCODE -ne 0) { throw 'Un test de mise à jour a échoué.' }
            return
        }
        & $harness $binary $scratch $stub
        if ($LASTEXITCODE -ne 0) { throw 'Un test a échoué.' }
        Write-Host 'Les quatre scénarios sont passés.'
    }

    if ($SkipEffects) {
        Write-Host 'Test des effets ignoré (-SkipEffects).'
    } else {
        # Needs the Microsoft Edge WebView2 runtime. Opens a small window for about 30 seconds.
        $effects = Join-Path $scratch 'EffectsTest.exe'
        & $compiler /nologo "/out:$effects" "/reference:$framework\System.Xaml.dll" /reference:System.Drawing.dll /reference:Microsoft.CSharp.dll @references (Join-Path $PSScriptRoot 'EffectsTest.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Échec de la compilation du test des effets.' }
        $env:VCM_EFFECTS_TEST_DATA = Join-Path $scratch 'effects-data'
        if ($MotionOnly) {
            & $effects $binary --motion-only
            if ($LASTEXITCODE -ne 0) { throw 'Le test WebView2 de réduction des animations a échoué.' }
            return
        }
        & $effects $binary
        $backgroundStatus = $LASTEXITCODE
        & $effects $binary --titles
        $titlesStatus = $LASTEXITCODE
        if ($backgroundStatus -ne 0 -or $titlesStatus -ne 0) {
            throw "Échec des tests WebView2 (fonds $backgroundStatus, titres $titlesStatus)."
        }
        Write-Host 'Les fonds de console et les titres animés sont affichés.'
    }
} finally {
    $env:VCM_EFFECTS_TEST_DATA = $previousEffectsData
    $resolved = (Resolve-Path -LiteralPath $scratch).ProviderPath
    if ((Split-Path -Parent $resolved) -eq $parent -and (Split-Path -Leaf $resolved) -match '^vcmqa-[a-f0-9]{12}$') {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
