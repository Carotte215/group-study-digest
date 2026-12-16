$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$refs = @('System','System.Core','System.Web.Extensions','System.Runtime','System.Runtime.InteropServices.WindowsRuntime','System.Runtime.WindowsRuntime','System.Drawing','WPF\UIAutomationClient','WPF\UIAutomationTypes','WPF\WindowsBase') | ForEach-Object { '/r:' + (Join-Path $framework ($_ + '.dll')) }
$refs += @('Foundation','Globalization','Graphics','Media','Storage') | ForEach-Object { '/r:' + (Join-Path $winmd ('Windows.' + $_ + '.winmd')) }
$files = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName
$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $out | Out-Null
& (Join-Path $framework 'csc.exe') /nologo /platform:x64 /target:winexe /codepage:65001 /optimize+ /warn:4 "/out:$out\QuietProbe.exe" @refs @files
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
Write-Output "Built $out\QuietProbe.exe"
