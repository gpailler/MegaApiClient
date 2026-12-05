<#
.SYNOPSIS
  Creates the storage layout required by the integration tests and updates Data/inputs.json.

.DESCRIPTION
  The layout is created with MEGAcmd (the official command line client) on two existing accounts,
  then the identifiers, dates and fingerprints of the nodes are read back with MegaApiClient
  and written to Data/inputs.json.

  The script can be run again on the same accounts: nodes of the layout are deleted and recreated.

  WARNING: any session currently opened in MEGAcmd is logged out.

.PARAMETER Account
  Email of the main account (the one used by the tests).

.PARAMETER Password
  Password of the main account (to store in the MEGAAPICLIENT_PASSWORD secret/environment variable).

.PARAMETER ShareAccount
  Email of the secondary account, sharing a folder with the main account.

.PARAMETER SharePassword
  Password of the secondary account.

.EXAMPLE
  ./Initialize-TestAccounts.ps1 -Account a@example.com -Password *** -ShareAccount b@example.com -SharePassword ***
#>
#Requires -Version 7.0
[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string] $Account,
  [Parameter(Mandatory)] [string] $Password,
  [Parameter(Mandatory)] [string] $ShareAccount,
  [Parameter(Mandatory)] [string] $SharePassword
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$dataPath = Join-Path $PSScriptRoot 'Data'
$inputsPath = Join-Path $dataPath 'inputs.json'

# --- MEGAcmd helpers -------------------------------------------------------------------------

$megaClient = @(
  (Get-Command 'MEGAclient' -ErrorAction SilentlyContinue)?.Source
  (Join-Path $env:LOCALAPPDATA 'MEGAcmd/MEGAclient.exe')
  (Get-Command 'mega-exec' -ErrorAction SilentlyContinue)?.Source
) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1

if (-not $megaClient) {
  throw 'MEGAcmd is not installed (https://mega.io/cmd or "scoop install megacmd").'
}

function Invoke-Mega {
  # Simple function on purpose: arguments such as -p must be forwarded to MEGAcmd as they are
  $Arguments = $args

  $output = & $megaClient @Arguments 2>&1 | ForEach-Object { "$_" }
  if ($LASTEXITCODE -ne 0) {
    # Do not display the arguments of the login command
    $displayedArguments = $Arguments[0] -eq 'login' ? 'login' : ($Arguments -join ' ')
    throw "MEGAcmd command '$displayedArguments' failed ($LASTEXITCODE): $($output -join [Environment]::NewLine)"
  }

  return $output
}

function Connect-Mega {
  param([string] $Email, [string] $AccountPassword)

  & $megaClient logout 2>&1 | Out-Null
  Invoke-Mega login $Email $AccountPassword | Out-Null
  Write-Host "Logged in as $Email"
}

function Remove-MegaNode {
  param([string] $Path)

  & $megaClient rm -r -f $Path 2>&1 | Out-Null
}

function Publish-MegaNode {
  param([string] $Path)

  # Remove any existing link to always get a link matching the current node
  & $megaClient export -d $Path 2>&1 | Out-Null
  $output = Invoke-Mega export -a -f $Path
  $link = [regex]::Match($output -join ' ', 'https://mega\.nz/\S+').Value
  if (-not $link) {
    throw "Unable to retrieve the public link of $Path"
  }

  return $link
}

# --- Layout ----------------------------------------------------------------------------------

# MEGAcmd does not upload a file already available in the account, including in an incoming share:
# it copies the existing node instead and the thumbnail/preview of such a copy cannot be changed.
# The layout of the main account is therefore created while the incoming share does not exist.
Write-Host '== Secondary account (cleanup)'
Connect-Mega $ShareAccount $SharePassword
Remove-MegaNode 'SharedRemoteFolder'

Write-Host '== Main account'
Connect-Mega $Account $Password
foreach ($node in 'Welcome to MEGA.pdf', 'SampleZipFile.zip', 'SharedFolder') {
  Remove-MegaNode $node
}

Invoke-Mega put (Join-Path $dataPath 'SampleZipFile.zip') 'SampleZipFile.zip' | Out-Null
Invoke-Mega mkdir -p 'SharedFolder/SharedSubFolder' | Out-Null
Invoke-Mega put (Join-Path $dataPath 'SampleFile.jpg') 'SharedFolder/SharedFile.jpg' | Out-Null
# The tests expect the thumbnail to be the first file attribute: the last attribute set comes first
Invoke-Mega preview -s 'SharedFolder/SharedFile.jpg' (Join-Path $dataPath 'SampleFile_preview.jpg') | Out-Null
Invoke-Mega thumbnail -s 'SharedFolder/SharedFile.jpg' (Join-Path $dataPath 'SampleFile_thumbnail.jpg') | Out-Null
Invoke-Mega put (Join-Path $dataPath 'SampleFileUpSideDown.jpg') 'SharedFolder/SharedSubFolder/SharedFileUpSideDown.jpg' | Out-Null

$folderLink = Publish-MegaNode 'SharedFolder'
$fileLink = Publish-MegaNode 'SharedFolder/SharedFile.jpg'
$zipFileLink = Publish-MegaNode 'SampleZipFile.zip'

$recoveryKey = (Invoke-Mega masterkey | Select-Object -Last 1).Trim()
$totalQuota = [long][regex]::Match((Invoke-Mega df) -join ' ', 'USED STORAGE:.*? of (\d+)').Groups[1].Value

Write-Host '== Secondary account'
Connect-Mega $ShareAccount $SharePassword
Invoke-Mega mkdir -p 'SharedRemoteFolder/SharedRemoteSubFolder/SharedRemoteSubSubFolder' | Out-Null
Invoke-Mega put (Join-Path $dataPath 'SampleFile.jpg') 'SharedRemoteFolder/SharedRemoteFile.jpg' | Out-Null
Invoke-Mega put (Join-Path $dataPath 'SampleFile.jpg') 'SharedRemoteFolder/SharedRemoteSubFolder/SharedRemoteSubFile.jpg' | Out-Null
Invoke-Mega share -a "--with=$Account" 'SharedRemoteFolder' | Out-Null

# Accept the contact request of the secondary account (does nothing if they are already contacts)
Write-Host '== Main account (contact request)'
Connect-Mega $Account $Password
& $megaClient ipc $ShareAccount -a 2>&1 | Out-Null

# The key of the share is only sent to a new contact when the owner of the share logs in again
Write-Host '== Secondary account (share key delivery)'
Connect-Mega $ShareAccount $SharePassword
Start-Sleep -Seconds 5

Write-Host '== Main account (share check)'
Connect-Mega $Account $Password
if (-not ((Invoke-Mega mount) -match "${ShareAccount}:SharedRemoteFolder")) {
  throw "The folder shared by $ShareAccount is not accessible from $Account"
}

# Handles of the nodes, indexed by name
$handles = @{}
foreach ($line in (Invoke-Mega find '/' --show-handles) + (Invoke-Mega find "${ShareAccount}:SharedRemoteFolder" --show-handles)) {
  $match = [regex]::Match($line, '([^/:]+) <H:(\S+)>$')
  if ($match.Success) {
    $handles[$match.Groups[1].Value] = $match.Groups[2].Value
  }
}

& $megaClient logout 2>&1 | Out-Null

# --- inputs.json -----------------------------------------------------------------------------

Write-Host '== Reading nodes with MegaApiClient'
$projectPath = Join-Path $PSScriptRoot '../MegaApiClient/MegaApiClient.csproj'
$buildOutput = & dotnet build $projectPath --configuration Release --framework netstandard2.0 2>&1
if ($LASTEXITCODE -ne 0) {
  throw "Unable to build MegaApiClient: $($buildOutput -join [Environment]::NewLine)"
}

Add-Type -Path (Join-Path $PSScriptRoot '../MegaApiClient/bin/Release/netstandard2.0/MegaApiClient.dll')

$client = [CG.Web.MegaApiClient.MegaApiClient]::new()
$client.Login($Account, $Password) | Out-Null
try {
  $nodes = @($client.GetNodes())
}
finally {
  $client.Logout()
}

function Get-Node {
  param([string] $Name, [string] $Type = $null)

  # Nodes are retrieved by handle because MegaApiClient is not always able to decrypt their name
  $found = @($nodes | Where-Object { $Type ? "$($_.Type)" -eq $Type : $_.Id -eq $handles[$Name] })
  if ($found.Count -ne 1) {
    throw "Expected a single node '$Name$Type' but found $($found.Count)"
  }

  return $found[0]
}

function Format-Date {
  param([DateTime] $Date)

  return ([DateTimeOffset]$Date.ToLocalTime()).ToString('yyyy-MM-ddTHH:mm:ss.fffffffzzz')
}

function Get-FolderInputs {
  param($Node, [switch] $WithParentId)

  $result = [ordered]@{}
  if ($WithParentId) {
    $result.ParentId = $Node.ParentId
  }

  $result.Id = $Node.Id
  $result.CreationDate = Format-Date $Node.CreationDate

  return $result
}

function Get-FileInputs {
  param($Node, $SameContentNode = $Node, [switch] $WithMetadata)

  # The modification date and the fingerprint are stored in the encrypted attributes of the node.
  # When MegaApiClient is not able to decrypt them, they are read from a node created from the same local file.
  $result = [ordered]@{
    Id               = $Node.Id
    Size             = $Node.Size
    CreationDate     = Format-Date $Node.CreationDate
    ModificationDate = Format-Date ($Node.ModificationDate ?? $SameContentNode.ModificationDate)
    Fingerprint      = $Node.Fingerprint ?? $SameContentNode.Fingerprint
  }

  if ($WithMetadata) {
    $result.Metadata = @($Node.FileAttributes | ForEach-Object {
        [ordered]@{ _comment = "$($_.Type)"; Id = $_.Handle; AttributeId = $_.Id }
      })
  }

  return $result
}

$sha256 = [System.Security.Cryptography.SHA256]::Create()
$recoveryKeyHash = [Convert]::ToBase64String($sha256.ComputeHash([Text.Encoding]::UTF8.GetBytes($recoveryKey)))
$recoveryKeyHash = $recoveryKeyHash.Replace('+', '-').Replace('/', '_').Replace('=', '')

$inputs = [ordered]@{
  UsernameAccount          = $Account
  TotalQuota               = $totalQuota

  _comment_MasterKeyHash   = 'SHA-256 hash of the recovery key (generated by Initialize-TestAccounts.ps1)'
  MasterKeyHash            = $recoveryKeyHash

  _comment_StorageLayout   = @(
    '+-Root'
    '|   +-SharedFolder                          (Outgoing Share)'
    '|       |-SharedFile.jpg'
    '|       +-SharedSubFolder'
    '|           |-SharedFileUpSideDown.jpg'
    '+-SampleZipFile.zip'
    '+-Trash'
    '+-Inbox'
    '+-Contacts'
    '  +-SharedRemoteFolder                     (Incoming Share)'
    '    |-SharedRemoteFile.jpg'
    '    +-SharedRemoteSubFolder'
    '      |-SharedRemoteSubFile.jpg'
    '      +-SharedRemoteSubSubFolder'
  )

  FileLink                 = $fileLink
  ZipFileLink              = $zipFileLink
  FolderLink               = $folderLink

  Root                     = Get-FolderInputs (Get-Node -Type 'Root')
  Trash                    = Get-FolderInputs (Get-Node -Type 'Trash')
  Inbox                    = Get-FolderInputs (Get-Node -Type 'Inbox')

  SharedFolder             = Get-FolderInputs (Get-Node 'SharedFolder')
  SharedFile               = Get-FileInputs (Get-Node 'SharedFile.jpg') -WithMetadata
  SharedSubFolder          = Get-FolderInputs (Get-Node 'SharedSubFolder')
  SharedFileUpSideDown     = Get-FileInputs (Get-Node 'SharedFileUpSideDown.jpg')
  SampleZipFile            = Get-FileInputs (Get-Node 'SampleZipFile.zip')

  SharedRemoteFolder       = Get-FolderInputs (Get-Node 'SharedRemoteFolder') -WithParentId
  SharedRemoteSubFolder    = Get-FolderInputs (Get-Node 'SharedRemoteSubFolder')
  SharedRemoteSubSubFolder = Get-FolderInputs (Get-Node 'SharedRemoteSubSubFolder')
  SharedRemoteFile         = Get-FileInputs (Get-Node 'SharedRemoteFile.jpg') (Get-Node 'SharedFile.jpg')
  SharedRemoteSubFile      = Get-FileInputs (Get-Node 'SharedRemoteSubFile.jpg') (Get-Node 'SharedFile.jpg')
}

$json = ($inputs | ConvertTo-Json -Depth 5) -replace '\r?\n', "`r`n"
[IO.File]::WriteAllText($inputsPath, $json + "`r`n", [Text.UTF8Encoding]::new($true))

Write-Host "== $inputsPath updated"
Write-Host "Do not forget to set the MEGAAPICLIENT_PASSWORD environment variable/secret with the password of $Account"
