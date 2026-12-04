param(
    [Parameter(Mandatory=$true)][string]$Project,
    [string]$Unity='C:/Program Files/Unity/Hub/Editor/6000.3.19f1/Editor/Unity.exe',
    [ValidateSet('Compile','Prepare','EditMode','PlayMode','Content','ExistingBuild','Player','Shaping','Final','TextOnly','CompletePrepare')][string]$Operation='Compile',
    [string]$Target='',
    [string]$TestFilter='RiseOn.Localization',
    [int]$Timeout=900,
    [switch]$Graphics,
    [Parameter(Mandatory=$true)][string]$Output
)
$ErrorActionPreference='Stop'
$projectPath=(Resolve-Path -LiteralPath $Project).Path
$package=Join-Path $projectPath 'LocalPackages/com.riseon.localization/package.json'
if(-not (Test-Path -LiteralPath $package)){throw 'Use a disposable sandbox with a copied package in LocalPackages/com.riseon.localization.'}
if($Timeout -lt 10 -or $Timeout -gt 3600){throw 'Timeout must be 10 to 3600 seconds.'}
$outputPath=[IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
if($Operation -eq 'Prepare'){
    # Resolve package resources first; TMP settings must be present before the fixture launch.
    & $PSCommandPath -Project $projectPath -Unity $Unity -Operation Compile -Target $Target -Timeout $Timeout -Output (Join-Path $outputPath 'prerequisites')
    if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
    & python -I (Join-Path $PSScriptRoot 'import-tmp-resources.py') --project $projectPath
    if($LASTEXITCODE -ne 0){throw 'TMP Essential Resources import failed.'}
}
$name=$Operation.ToLowerInvariant()+$(if($Target){'-'+$Target.ToLowerInvariant()})
$log=Join-Path $outputPath ($name+'.log')
$arguments=@('-batchmode','-projectPath',('"'+$projectPath+'"'),'-logFile',('"'+$log+'"'),'-localizationEvidence',('"'+$outputPath+'"'))
if(-not $Graphics){$arguments+='-nographics'}
if($Target){$arguments+=@('-buildTarget',$Target)}
if($Operation -in @('EditMode','PlayMode')){
    $arguments+=@('-runTests','-testPlatform',$Operation,'-testFilter',$TestFilter,'-testResults',('"'+(Join-Path $outputPath ($name+'.xml'))+'"'))
}else{
    $method=switch($Operation){
        'Prepare' {'RiseOn.Localization.Tests.LocalizationAcceptance.Prepare'}
        'CompletePrepare' {'RiseOn.Localization.Tests.LocalizationAcceptance.CompletePrepare'}
        'TextOnly' {'RiseOn.Localization.Tests.LocalizationAcceptance.RemoveAssetsForTextOnlyRegression'}
        'Content' {'RiseOn.Localization.Tests.LocalizationAcceptance.BuildContent'}
        'ExistingBuild' {'RiseOn.Localization.Tests.LocalizationAcceptance.ExistingBuild'}
        'Player' {'RiseOn.Localization.Tests.LocalizationAcceptance.BuildPlayer'}
        'Shaping' {'RiseOn.Localization.Tests.LocalizationRenderingSpike.Run'}
        'Final' {'RiseOn.Localization.Tests.LocalizationAcceptance.CompileFinal'}
        default {''}
    }
    if($method){$arguments+=@('-executeMethod',$method)}
    $arguments+='-quit'
}
$process=Start-Process -FilePath $Unity -ArgumentList $arguments -WindowStyle Hidden -PassThru
$process.Id | Set-Content -LiteralPath (Join-Path $outputPath ($name+'.pid'))
if(-not $process.WaitForExit($Timeout*1000)){
    Stop-Process -Id $process.Id -Force
    'TIMEOUT' | Set-Content -LiteralPath (Join-Path $outputPath ($name+'.exit'))
    throw "Unity $Operation exceeded $Timeout seconds; stopped only the process this command launched."
}
$process.Refresh()
$process.ExitCode | Set-Content -LiteralPath (Join-Path $outputPath ($name+'.exit'))
[pscustomobject]@{Operation=$Operation;Target=$Target;Exit=$process.ExitCode;Log=$log} | ConvertTo-Json -Compress
if($Operation -eq 'Prepare' -and $process.ExitCode -eq 0){
    & $PSCommandPath -Project $projectPath -Unity $Unity -Operation CompletePrepare -Target $Target -Timeout $Timeout -Output $outputPath
    exit $LASTEXITCODE
}
exit $process.ExitCode
