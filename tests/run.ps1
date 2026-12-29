# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

param([switch]$WithCard)
$ErrorActionPreference = 'Stop'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$refs = @('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object { "/r:$fw\WPF\$_.dll" }
function Run-WpfCheck([string]$Name, [string[]]$Options=@()) {
    $exe = ".\.build\$Name.exe"
    & "$fw\csc.exe" /nologo /codepage:65001 /target:exe /r:System.Xaml.dll @refs "/out:$exe" "$PSScriptRoot\$Name.cs"
    if ($LASTEXITCODE) { throw "Could not compile $Name" }
    & $exe @Options
    if ($LASTEXITCODE) { throw "$Name failed" }
}

Push-Location "$PSScriptRoot\.."
try {
    $null = New-Item -ItemType Directory -Force -Path '.build'
    Run-WpfCheck 'Verify'
    if ($WithCard) {
        Run-WpfCheck 'Smoke'
        & py -3.12 -X utf8 "$PSScriptRoot\integration.py"
        if ($LASTEXITCODE) { throw 'Card integration tests failed' }
    } else { Run-WpfCheck 'Smoke' @('--preview') }
} finally { Pop-Location }
