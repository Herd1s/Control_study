param([string]$MSBuild)
$ErrorActionPreference = 'Stop'
$sdkVersion = '1.0.3800.47'
$packageHash = '56C9F26BDD07916A2D1949FB58A5C7E434DFA1173577DCA879206050C4E718DB'
$packageDirectory = Join-Path $PSScriptRoot 'packages'
$sdkDirectory = Join-Path $packageDirectory "Microsoft.Web.WebView2.$sdkVersion"
$package = Join-Path $packageDirectory "microsoft.web.webview2.$sdkVersion.nupkg"
New-Item -ItemType Directory -Force -Path $packageDirectory | Out-Null
if (-not (Test-Path -LiteralPath $package)) {
    Invoke-WebRequest -Uri "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$sdkVersion/microsoft.web.webview2.$sdkVersion.nupkg" -OutFile $package
}
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne $packageHash) { throw 'The pinned WebView2 SDK package hash did not match.' }
if (-not (Test-Path -LiteralPath (Join-Path $sdkDirectory 'build\native\include\WebView2.h'))) {
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $sdkDirectory)
}
if (-not $MSBuild) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $installation = (& $vswhere -latest -version '[17.0,18.0)' -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
    if (-not $installation) { throw 'Visual Studio 2022 C++ tools (v143) are required.' }
    $MSBuild = Join-Path $installation 'MSBuild\Current\Bin\MSBuild.exe'
}
& $MSBuild (Join-Path $PSScriptRoot 'ControlLabWebView.vcxproj') /nologo /m /p:Configuration=Release /p:Platform=x64 /verbosity:minimal
if ($LASTEXITCODE -ne 0) { throw 'Native WebView host build failed.' }
$destination = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\Assets\Plugins\x86_64'))
New-Item -ItemType Directory -Force -Path $destination | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'build\x64\Release\ControlLabWebView.dll') -Destination (Join-Path $destination 'ControlLabWebView.dll') -Force
Copy-Item -LiteralPath (Join-Path $sdkDirectory 'LICENSE.txt') -Destination (Join-Path $PSScriptRoot 'WebView2-SDK-LICENSE.txt') -Force
Copy-Item -LiteralPath (Join-Path $sdkDirectory 'NOTICE.txt') -Destination (Join-Path $PSScriptRoot 'WebView2-SDK-NOTICE.txt') -Force
$noticeDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\Assets\StreamingAssets\ThirdPartyNotices\WebViewHost'))
New-Item -ItemType Directory -Force -Path $noticeDirectory | Out-Null
foreach ($name in @('WebView2-SDK-LICENSE.txt', 'WebView2-SDK-NOTICE.txt', 'ControlLabWebView-NOTICE.txt')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination (Join-Path $noticeDirectory $name) -Force
}
Get-FileHash -LiteralPath (Join-Path $destination 'ControlLabWebView.dll') -Algorithm SHA256
