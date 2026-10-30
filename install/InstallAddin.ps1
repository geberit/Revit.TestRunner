############################################################################################################
#
# Script to install the Revit.TestRunner Addin for Autodesk Revit
# The .addin file will be copied to the addin folder of Revit:
#   Revit 2026      => %ProgramData%\Autodesk\Revit\Addins\<version>
#   Revit 2027 and later => %AppData%\Autodesk\Revit\Addins\<version>
#
# The executable assembly will be set in the target addin file on basis of the current folder.
#
#
# Created by Tobias Flöscher, Geberit Verwaltungs AG
# Date: 04.10.2019
#
# To enable PowerShell Scripts run in a Command Prompt as Administrator:
# c:\windows\syswow64\WindowsPowerShell\v1.0\powershell.exe -command set-executionpolicy unrestricted
#
# InputParameter:
# - Revit version number => ex. 2026
#
############################################################################################################

param (
    [int]$revitVersion = 2026
)

# Exit Codes
$errorAddinFileDoesNotExist = 111
$errorAssemblyFileDoesNotExist = 112
$errorAddinDirTargetDoesNotExist = 113
$errorAddinVerificationFailed = 114

function Write-Step([string]$text) { Write-Host "  - $text" }
function Write-Ok([string]$text) { Write-Host "  OK   $text" -ForegroundColor Green }
function Write-Warn([string]$text) { Write-Host "  WARN $text" -ForegroundColor Yellow }
function Write-Fail([string]$text, [int]$exitCode) {
    Write-Host "  FAIL $text" -ForegroundColor Red
    Write-Host
    Write-Host "Installation failed (exit code $exitCode)" -ForegroundColor Red
    Write-Host
    exit $exitCode
}

$binPath = $PSScriptRoot
$addinFile = "Revit.TestRunner.addin"
$assemblyFileName = Join-Path -Path $binPath -ChildPath "Addin\$revitVersion\Revit.TestRunner.Addin.dll"
$addinFileName = Join-Path -Path $binPath -ChildPath $addinFile

$addinRootPath = $env:ProgramData
if($revitVersion -ge 2027){$addinRootPath = $env:AppData}
$addinVersionPath = Join-Path -Path $addinRootPath -ChildPath "Autodesk\Revit\Addins\$revitVersion"
$targetAddinFile = Join-Path -Path $addinVersionPath -ChildPath $addinFile

$supportedVersions = @(Get-ChildItem -Path (Join-Path $binPath "Addin") -Directory -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Name)

Write-Host "##### Install Revit.TestRunner for Revit $revitVersion #####"
Write-Host
Write-Host "  Package folder     : $binPath"
Write-Host "  Supported versions : $($supportedVersions -join ', ')"
Write-Host "  Add-in assembly    : $assemblyFileName"
Write-Host "  Manifest source    : $addinFileName"
Write-Host "  Manifest target    : $targetAddinFile"
Write-Host

# Validate
Write-Host "Validate"
if(!(Test-Path $addinFileName)){
    Write-Fail "source manifest does not exist '$addinFileName'" $errorAddinFileDoesNotExist
}
Write-Ok "source manifest found"

if(!(Test-Path $assemblyFileName)){
    Write-Fail "add-in assembly does not exist '$assemblyFileName'. Revit $revitVersion is not supported by this package (supported: $($supportedVersions -join ', '))" $errorAssemblyFileDoesNotExist
}
$assemblyVersion = (Get-Item $assemblyFileName).VersionInfo.FileVersion
Write-Ok "add-in assembly found (version $assemblyVersion)"

$revitExe = Join-Path -Path $env:ProgramFiles -ChildPath "Autodesk\Revit $revitVersion\Revit.exe"
if(Test-Path $revitExe){
    Write-Ok "Revit $revitVersion installed ($revitExe)"
}
else{
    Write-Warn "Revit $revitVersion not found at '$revitExe'"
}

if(!(Test-Path $addinVersionPath)){
    if($revitVersion -ge 2027){
        Write-Step "create add-in folder '$addinVersionPath'"
        New-Item -ItemType Directory -Path $addinVersionPath -Force | Out-Null
    }
    if(!(Test-Path $addinVersionPath)){
        Write-Fail "target add-in folder does not exist '$addinVersionPath'. Is Revit $revitVersion installed?" $errorAddinDirTargetDoesNotExist
    }
}
Write-Ok "target add-in folder found"

# Other manifests with the same AddInId (e.g. from a developer build) are loaded by Revit as well and conflict
[xml]$sourceXml = Get-Content $addinFileName
$addinId = $sourceXml.RevitAddIns.AddIn.AddInId
Get-ChildItem -Path $addinVersionPath -Filter *.addin -File |
    Where-Object { $_.Name -ne $addinFile -and (Select-String -Path $_.FullName -Pattern $addinId -SimpleMatch -Quiet) } |
    ForEach-Object { Write-Warn "another manifest with the same AddInId exists, remove it to avoid conflicts: '$($_.FullName)'" }
Write-Host

# Install
Write-Host "Install"
if(Test-Path $targetAddinFile){
    [xml]$existingXml = Get-Content $targetAddinFile
    Write-Step "replace existing manifest (assembly was '$($existingXml.RevitAddIns.AddIn.Assembly)')"
}
Copy-Item $addinFileName -Destination $addinVersionPath -Force
(Get-Content $targetAddinFile).Replace('###insertExecutingAssembly###', $assemblyFileName) | Set-Content $targetAddinFile
Write-Ok "manifest written"
Write-Host

# Verify
Write-Host "Verify"
[xml]$targetXml = Get-Content $targetAddinFile
$installedAssembly = $targetXml.RevitAddIns.AddIn.Assembly
if(!(Test-Path $installedAssembly)){
    Write-Fail "manifest points to a missing assembly '$installedAssembly'" $errorAddinVerificationFailed
}
Write-Ok "Assembly      : $installedAssembly"
Write-Ok "FullClassName : $($targetXml.RevitAddIns.AddIn.FullClassName)"
Write-Ok "AddInId       : $($targetXml.RevitAddIns.AddIn.AddInId)"
Write-Host

Write-Host "Installation successful. Restart Revit $revitVersion to load Revit.TestRunner $assemblyVersion." -ForegroundColor Green
Write-Host "Client applications: $(Join-Path $binPath 'Client')"
Write-Host