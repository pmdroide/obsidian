<#
.SYNOPSIS
Publish the Obsidian setup program (source + editor + FMOD) as one Windows x64 executable.
.EXAMPLE
.\Tools\Scripts\build-setup.ps1
#>
[CmdletBinding()]
param([string]$Output = 'Builds\Setup')

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$setupOutput = [System.IO.Path]::GetFullPath($(if ([System.IO.Path]::IsPathRooted($Output)) { $Output } else { Join-Path $root $Output }))
& dotnet publish (Join-Path $root 'Tools\Setup\Setup.csproj') -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:PublishTrimmed=true -p:DebugType=none -o $setupOutput
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Host ('Setup ready: ' + (Join-Path $setupOutput 'obsidian-setup.exe'))
