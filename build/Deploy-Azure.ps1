<#
.SYNOPSIS
    Deploys Backlog's cloud sync tier from a developer machine, using your own
    Azure sign-in.

.DESCRIPTION
    The same work the Deploy Sync and Deploy All workflows do, run locally against
    the same template and parameter file. Use it to deploy while the workflow's
    Azure access is broken, and to preview a template change before pushing it.

    Modes mirror the workflows so a local run and a CI run mean the same thing:

      validate   Template correctness only. Nothing is created or changed.
      what-if    Validate, then show what a deploy would change. Still no changes.
      deploy     Apply. This provisions and then pushes the service.

    It deliberately does not create the resource group: the template is
    resource-group scoped, and letting a typo spawn a second group is worse than
    failing.

    The sync tier lands in JS-AI by default. One thing that makes dangerous:
    `azd down` on the sync environment deletes the resource group it was pointed
    at, with everything else in it. Never run it against a shared group; remove
    the sync resources by hand instead.

    The sync tier needs no secret in the process environment. The key the sync
    service signs device tokens with lives in Key Vault kv-backlog-sync-we as
    sync-token-signing-key and is read by the service's managed identity (local
    ADR 0093 §16); the script only warns when the vault does not list it yet, because
    the service then refuses to start. Seeding and rotating it is
    docs/deployment/sync.md, "Rotating the signing key".

.PARAMETER Component
    Which component to act on. Only sync remains, and it is the default.

.PARAMETER Mode
    validate, what-if, or deploy. Defaults to what-if, which changes nothing.

.PARAMETER SubscriptionId
    Target subscription. Defaults to the Sponsorship subscription the sync tier
    lives in.

.PARAMETER SyncResourceGroup
    Existing resource group for the sync tier. Defaults to JS-AI: one personal
    deployment does not earn a group of its own.

.PARAMETER SyncLocation
    Region for the azd environment. Defaults to westeurope, matching every other
    group in the subscription.

.PARAMETER SyncEnvironment
    azd environment name. Defaults to backlog-sync.

.EXAMPLE
    ./build/Deploy-Azure.ps1
    Previews the sync deployment. Changes nothing.

.EXAMPLE
    ./build/Deploy-Azure.ps1 -Mode deploy
    Provisions and pushes the sync service, then prints the sync endpoint.
#>
#Requires -Version 7.0
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('sync')]
    [string]$Component = 'sync',

    [ValidateSet('validate', 'what-if', 'deploy')]
    [string]$Mode = 'what-if',

    [ValidatePattern('^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$')]
    [string]$SubscriptionId = '8235e3b9-4cd0-4426-879a-471503d9e4fc',

    [string]$SyncResourceGroup = 'JS-AI',
    [string]$SyncLocation = 'westeurope',
    [string]$SyncEnvironment = 'backlog-sync'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repositoryRoot = Split-Path -Parent $PSScriptRoot

function Write-Step([string] $Message) {
    Write-Host ''
    Write-Host "==> $Message" -ForegroundColor Cyan
}

function Invoke-Native {
    <#
        az writes its own diagnostics; this only turns a non-zero exit into a
        terminating error, which native commands do not do on their own.
    #>
    param([scriptblock] $Command, [string] $What)

    & $Command
    if ($LASTEXITCODE -ne 0) {
        throw "$What failed with exit code $LASTEXITCODE."
    }
}

function Assert-Tool([string] $Name, [string] $Install) {
    if (-not (Get-Command $Name -ErrorAction SilentlyContinue)) {
        throw "$Name is not on PATH. Install it with: $Install"
    }
}

function Assert-AzureAccess([string] $Subscription) {
    <#
        `az account show` reads a cached account record and succeeds against a
        token that can no longer do anything — which is exactly how a CI runner
        once passed its own sign-in check and then failed the deployment with
        AADSTS50076. So prove access with a real management-plane
        call instead.
    #>
    Assert-Tool -Name 'az' -Install 'winget install Microsoft.AzureCLI'

    az account show --only-show-errors --output none 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw "Not signed in to Azure. Run: az login --tenant innovadis.com"
    }

    Invoke-Native { az account set --subscription $Subscription --only-show-errors } `
        "Selecting subscription $Subscription"

    $probe = az group list --subscription $Subscription --query "[0].name" --output tsv 2>&1
    if ($LASTEXITCODE -ne 0) {
        Write-Host $probe -ForegroundColor Red
        throw @"
Signed in, but the management plane refused the request.

If this is AADSTS50076, the token lacks an MFA claim: a cached or non-interactive
session cannot satisfy the tenant's conditional-access policy. Re-authenticate
interactively:

    az login --tenant innovadis.com
"@
    }

    $account = az account show --query "{name:name, user:user.name}" --output json | ConvertFrom-Json
    Write-Host "Signed in as $($account.user) on '$($account.name)'." -ForegroundColor DarkGray
}

function Test-SyncSigningKeyInVault([string] $Subscription) {
    <#
        Warns when kv-backlog-sync-we does not list the signing key secret: the sync
        service reads it on start and refuses to come up without it. Only the
        secret's name is read, never its value, and a vault this principal cannot
        list is a warning too - the provision itself does not need it.
    #>
    $names = az keyvault secret list `
        --vault-name 'kv-backlog-sync-we' `
        --subscription $Subscription `
        --query '[].name' `
        --only-show-errors `
        --output json 2>$null
    if ($LASTEXITCODE -ne 0 -or -not $names) {
        Write-Warning "Could not list the secrets of Key Vault 'kv-backlog-sync-we'. The sync service starts only once it holds 'sync-token-signing-key'; see docs/deployment/sync.md."
        return
    }

    if (@($names | ConvertFrom-Json) -notcontains 'sync-token-signing-key') {
        Write-Warning "Key Vault 'kv-backlog-sync-we' holds no 'sync-token-signing-key' yet, so the deployed sync service will not start. Seed it as docs/deployment/sync.md, 'Rotating the signing key', describes."
    }
}

function Assert-ResourceGroup([string] $Name, [string] $Subscription) {
    az group show --name $Name --subscription $Subscription --output none 2>$null
    if ($LASTEXITCODE -ne 0) {
        throw @"
Resource group '$Name' does not exist in subscription $Subscription.

This script does not create resource groups: the template is resource-group
scoped, and a mistyped name would otherwise quietly provision a second one.
Create it first:

    az group create --name $Name --location <region> --subscription $Subscription
"@
    }
}

function Deploy-Sync {
    if (-not $SyncResourceGroup) {
        throw 'SyncResourceGroup is empty. Pass an existing group, or leave the default; see docs/deployment/sync.md.'
    }

    Assert-Tool -Name 'azd' -Install 'winget install Microsoft.Azd'
    Assert-ResourceGroup -Name $SyncResourceGroup -Subscription $SubscriptionId
    Test-SyncSigningKeyInVault -Subscription $SubscriptionId

    Push-Location $repositoryRoot
    try {
        Write-Step 'Signing azd in'
        # Separate from the az sign-in above: azd keeps its own token cache.
        Invoke-Native { azd auth login } 'azd auth login'

        Write-Step "Selecting azd environment $SyncEnvironment"
        # `azd env new` is not idempotent, so select an existing one and only
        # create when that fails.
        azd env select $SyncEnvironment 2>$null
        if ($LASTEXITCODE -ne 0) {
            Invoke-Native {
                azd env new $SyncEnvironment `
                    --subscription $SubscriptionId `
                    --location $SyncLocation `
                    --no-prompt
            } 'azd env new'
        }

        # infra/sync/main.bicep is resource-group scoped, so azd deploys into an
        # existing group rather than creating one.
        Invoke-Native { azd env set AZURE_RESOURCE_GROUP $SyncResourceGroup } 'azd env set'

        Write-Step 'Previewing infrastructure changes'
        Invoke-Native { azd provision --preview --no-prompt } 'azd provision --preview'

        if ($Mode -ne 'deploy') { return }

        if (-not $PSCmdlet.ShouldProcess($SyncResourceGroup, 'Provision and deploy the sync service')) {
            return
        }

        Write-Step 'Provisioning infrastructure'
        Invoke-Native { azd provision --no-prompt } 'azd provision'

        Write-Step 'Deploying the sync service'
        Invoke-Native { azd deploy sync --no-prompt } 'azd deploy'

        $values = azd env get-values --output json 2>$null | ConvertFrom-Json
        if ($values -and $values.PSObject.Properties.Name -contains 'SYNC_SERVICE_URI') {
            Write-Host ''
            Write-Host ("Sync endpoint: {0}" -f $values.SYNC_SERVICE_URI) -ForegroundColor Green
        }
    }
    finally {
        Pop-Location
    }
}

Write-Step "Backlog Azure deployment - component '$Component', mode '$Mode'"
Assert-AzureAccess -Subscription $SubscriptionId

Deploy-Sync

Write-Host ''
if ($Mode -eq 'deploy' -and -not $WhatIfPreference) {
    Write-Host 'Done.' -ForegroundColor Green
}
elseif ($WhatIfPreference) {
    Write-Host 'Done. Nothing was changed - -WhatIf was passed.' -ForegroundColor Green
}
else {
    Write-Host "Done. Nothing was changed - mode was '$Mode'." -ForegroundColor Green
}
