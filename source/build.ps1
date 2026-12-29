# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

param([string]$Destination="$PSScriptRoot\..\CyberDice.exe")
$ErrorActionPreference='Stop'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$d = "$PSScriptRoot\desktop"
$refs = @('WindowsBase','PresentationCore','PresentationFramework') | ForEach-Object { "/r:$fw\WPF\$_.dll" }
$sources = (Get-ChildItem -LiteralPath $d -Filter '*.cs').FullName
& "$fw\csc.exe" /nologo /optimize+ /codepage:65001 /target:exe /platform:anycpu /r:System.Numerics.dll /r:System.Xaml.dll @refs "/win32icon:$d\Dice.ico" "/resource:$d\Main.xaml,Main.xaml" "/resource:$d\Shapes.txt,Shapes.txt" "/resource:$d\Voronoi.bin,Voronoi.bin" "/resource:$PSScriptRoot\..\LICENSE,LICENSE" "/out:$Destination" @sources
if ($LASTEXITCODE) {throw 'CyberDice build failed'}
