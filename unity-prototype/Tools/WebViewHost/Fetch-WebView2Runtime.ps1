<#
.SYNOPSIS
Download/verify the Microsoft Evergreen bootstrapper for packaging. Never executes it.
#>
[CmdletBinding()]
param([switch]$Refresh, [string]$DestinationDirectory)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$sourceUrl = 'https://go.microsoft.com/fwlink/p/?LinkId=2124703'
if (-not $DestinationDirectory) { $DestinationDirectory = Join-Path $PSScriptRoot 'packages\runtime' }
$directory = [IO.Path]::GetFullPath($DestinationDirectory)
New-Item -ItemType Directory -Force -Path $directory | Out-Null
$installer = Join-Path $directory 'MicrosoftEdgeWebview2Setup.exe'
$record = Join-Path $directory 'webview2-bootstrapper.json'
$temporary = Join-Path $directory ('bootstrapper-' + [Guid]::NewGuid().ToString('N') + '.exe')
$downloaded = $false
$resolvedUrl = $sourceUrl
try {
    if ($Refresh -or -not (Test-Path -LiteralPath $installer)) {
        $response = Invoke-WebRequest -Uri $sourceUrl -OutFile $temporary -PassThru -UseBasicParsing
        if ($response.BaseResponse.PSObject.Properties.Name -contains 'RequestMessage') {
            $resolvedUrl = $response.BaseResponse.RequestMessage.RequestUri.AbsoluteUri
        } elseif ($response.BaseResponse.PSObject.Properties.Name -contains 'ResponseUri') {
            $resolvedUrl = $response.BaseResponse.ResponseUri.AbsoluteUri
        }
        $candidate = $temporary
        $downloaded = $true
    } else {
        $candidate = $installer
    }
    $signature = Get-AuthenticodeSignature -LiteralPath $candidate
    if ($signature.Status -ne 'Valid' -or $null -eq $signature.SignerCertificate) {
        throw "WebView2 bootstrapper Authenticode verification failed: $($signature.Status)."
    }
    $publisher = $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false)
    if ($publisher -cne 'Microsoft Corporation') { throw "Unexpected WebView2 bootstrapper publisher: $publisher" }
    $hash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash.ToLowerInvariant()
    $size = (Get-Item -LiteralPath $candidate).Length
    if ($size -lt 100000 -or $size -gt 20MB) { throw 'The download is not a plausible Evergreen bootstrapper.' }
    if (-not $downloaded -and (Test-Path -LiteralPath $record)) {
        $previous = Get-Content -LiteralPath $record -Raw | ConvertFrom-Json
        if ($previous.sha256 -cne $hash) { throw 'The cached WebView2 bootstrapper changed. Use -Refresh to fetch and verify a fresh Microsoft copy.' }
        $resolvedUrl = $previous.resolvedUrl
    }
    if ($downloaded) { Move-Item -LiteralPath $temporary -Destination $installer -Force }
    $manifest = [ordered]@{
        schema = 1
        component = 'Microsoft Edge WebView2 Evergreen Bootstrapper'
        sourceUrl = $sourceUrl
        resolvedUrl = $resolvedUrl
        sha256 = $hash
        size = $size
        publisher = $publisher
        signerSubject = $signature.SignerCertificate.Subject
        signerThumbprint = $signature.SignerCertificate.Thumbprint
        signatureStatus = [string]$signature.Status
        fileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($installer).FileVersion
        verifiedAtUtc = [DateTime]::UtcNow.ToString('o')
        requiresInternetWhenRuntimeMissing = $true
        executed = $false
    }
    [IO.File]::WriteAllText($record, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    [pscustomobject]@{ InstallerPath = $installer; Sha256 = $hash; RecordPath = $record; Publisher = $publisher }
} finally {
    if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
}
