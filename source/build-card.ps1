# SPDX-License-Identifier: LicenseRef-MITNC-1.1
# Rights-Reserved: TDM reserved under EU 2019/790 Art. 4(3), subject to LICENSE

param([string]$Dev='D:\JavaCardDev',[string]$Scratch="$PSScriptRoot\..\.build\card")
$ErrorActionPreference = 'Stop'
$tools = Join-Path $Dev 'tools'
$exp = Join-Path $tools 'api_export_files_3.0.5'
$sdk = Join-Path $Dev 'sdks\jc305u4_kit\lib\api_classic.jar'
$dir = (New-Item -ItemType Directory -Force -Path $Scratch).FullName
$cp = "$tools\lib\*"
$pkg = '0xF0:0x43:0x59:0x42:0x45:0x52:0x44:0x49'
& javac --release 8 -g:none -encoding UTF-8 -classpath $sdk -d $dir "$PSScriptRoot\card\CyberDice.java"
if ($LASTEXITCODE) { throw 'javac failed' }
& java "-Djc.home=$tools" -cp $cp com.sun.javacard.converter.Main -target 3.0.5 -classdir $dir -exportpath $exp -applet "${pkg}:0x01" lab.dice.CyberDice -out CAP EXP -d $dir lab.dice $pkg 1.0
if ($LASTEXITCODE) { throw 'converter failed' }
$cap = Join-Path $dir 'lab\dice\javacard\dice.cap'
$exports = (Get-ChildItem -LiteralPath $exp -Recurse -Filter '*.exp').FullName
& java "-Djc.home=$tools" -cp $cp com.sun.javacard.offcardverifier.Verifier -target 3.0.5 @exports $cap
if ($LASTEXITCODE) { throw 'verifycap failed' }
Copy-Item -LiteralPath $cap -Destination "$PSScriptRoot\..\CyberDice.cap"
