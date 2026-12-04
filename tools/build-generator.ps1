param([switch]$Check,[string]$Dotnet='dotnet')
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$version = & $Dotnet --version
if($LASTEXITCODE -ne 0 -or $version -ne '8.0.408'){throw "Use .NET SDK 8.0.408; selected '$version'."}
& $Dotnet build "$root/Generator~/RiseOn.Localization.Generator.csproj" --configuration Release --nologo /p:RestoreLockedMode=true "/p:PathMap=$root=/_/Localization"
if($LASTEXITCODE -ne 0){throw 'Generator build failed.'}
$built="$root/Generator~/bin/Release/netstandard2.0/RiseOn.Localization.Generator.dll"
$output="$root/Runtime/Analyzer/RiseOn.Localization.Generator.dll"
if($Check){if((Get-FileHash $built).Hash -ne (Get-FileHash $output).Hash){throw 'Generator bytes differ.'}}
else{New-Item -ItemType Directory -Force (Split-Path $output) | Out-Null; Copy-Item -LiteralPath $built -Destination $output -Force}
