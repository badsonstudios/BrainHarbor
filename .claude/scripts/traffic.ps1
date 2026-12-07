# Open the local BrainHarbor traffic dashboard (WI-587) at http://localhost:5086.
# Reads App Insights with your own `az login`; if it says the login expired:
#   az login --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b
$root = Resolve-Path (Join-Path $PSScriptRoot "..\..")
az account get-access-token --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b --query expiresOn -o tsv *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Error "Azure login missing or expired. Run: az login --tenant d093e636-36b2-4ef1-81f2-bbea026bf10b"
    exit 1
}
dotnet run --project (Join-Path $root "tools\BrainHarbor.Traffic") --launch-profile http
