param(
    [string]$Destination = (Join-Path $PSScriptRoot 'bin'),
    [switch]$IncludeTests
)
$ErrorActionPreference = 'Stop'
$fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (-not (Test-Path -LiteralPath (Join-Path $fx 'csc.exe'))) {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$csc = Join-Path $fx 'csc.exe'
function Resolve-FrameworkDll([string]$Name) {
    foreach ($dir in @($fx, (Join-Path $fx 'WPF'), (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'), (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\WPF'))) {
        $candidate = Join-Path $dir ($Name + '.dll')
        if(Test-Path -LiteralPath $candidate) { return $candidate }
    }
    $gac = Join-Path $env:WINDIR ('Microsoft.NET\assembly\GAC_MSIL\' + $Name)
    $alt = Get-ChildItem -LiteralPath $gac -Recurse -File -Filter ($Name + '.dll') -ErrorAction SilentlyContinue | Select-Object -First 1
    if($alt) { return $alt.FullName }
    throw ("Framework assembly unavailable: " + $Name)
}
$dest = [System.IO.Path]::GetFullPath($Destination)
[void](New-Item -ItemType Directory -Path $dest -Force)
$iconTool=Join-Path $dest 'IconMaker.exe'
$icon=Join-Path $dest 'App.ico'
$basic=@('/nologo','/platform:anycpu','/optimize+','/codepage:65001','/utf8output','/langversion:5','/warn:4')
& $csc @basic '/target:exe' ('/out:'+$iconTool) ('/reference:'+(Resolve-FrameworkDll 'System.Drawing')) (Join-Path $PSScriptRoot 'Icon.cs')
if($LASTEXITCODE -ne 0){throw 'Icon tool build failed'}
& $iconTool $icon
if($LASTEXITCODE -ne 0){throw 'Icon build failed'}
$assemblies=@('System','System.Core','System.Security','System.Xml','System.Xml.Linq','System.IO.Compression','System.IO.Compression.FileSystem','System.Windows.Forms','Accessibility','System.Drawing','WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes','UIAutomationClient','System.Xaml')
$compiler = $basic + @('/win32icon:'+$icon) + @('/win32manifest:'+(Join-Path $PSScriptRoot 'Manifest.xml')) + @('/resource:'+(Join-Path $PSScriptRoot 'Window.xaml')+',Window.xaml')
foreach($name in $assemblies){$compiler+=('/reference:'+(Resolve-FrameworkDll $name))}
$source=@('AssemblyInfo.cs','Core.cs','Products.cs','ProductPortal.cs','ProductRun.cs','TemporaryDownload.cs','Markets.cs','Access.cs','Browser.cs','Launcher.cs','NativeAccounts.cs','Flow.cs','SupportLog.cs','Panel.cs','DateSelection.cs','Periods.cs','MultiRun.cs','ResultFiles.cs','Program.cs') | ForEach-Object {Join-Path $PSScriptRoot $_}
& $csc @compiler '/target:winexe' ('/out:'+(Join-Path $dest 'ShopExport.exe')) @source
if($LASTEXITCODE -ne 0){throw 'App build failed'}
& $csc @compiler '/target:exe' ('/out:'+(Join-Path $dest 'ShopExportCLI.exe')) @source
if($LASTEXITCODE -ne 0){throw 'CLI build failed'}
if($IncludeTests) {
   & $csc @compiler '/target:exe' '/main:MyShop.Checks' ('/out:'+(Join-Path $dest 'Checks.exe')) ('/reference:'+(Resolve-FrameworkDll 'UIAutomationProvider')) @source (Join-Path $PSScriptRoot 'Checks.cs') (Join-Path $PSScriptRoot 'ProductChecks.cs') (Join-Path $PSScriptRoot 'SidebarCheck.cs') (Join-Path $PSScriptRoot 'PeriodChecks.cs') (Join-Path $PSScriptRoot 'ResultFilesChecks.cs')
   if($LASTEXITCODE -ne 0){throw 'Test build failed'}
}
Write-Output ('Built files in ' + $dest)
