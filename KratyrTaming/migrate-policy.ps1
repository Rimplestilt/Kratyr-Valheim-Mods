[CmdletBinding(DefaultParameterSetName='Prepare')]
param(
    [Parameter(Mandatory)][string]$Policy,
    [Parameter(Mandatory)][string]$Bundle,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string]$LegacyRules,
    [Parameter(Mandatory,ParameterSetName='Prepare')][string[]]$Species,
    [Parameter(Mandatory,ParameterSetName='Apply')][switch]$Apply,
    [Parameter(Mandatory,ParameterSetName='Rollback')][switch]$Rollback
)
$ErrorActionPreference = 'Stop'
$target = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Policy)
$journal = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Bundle)
$operation = switch ($PSCmdlet.ParameterSetName) {
    'Prepare' { '--prepare-policy'; (Resolve-Path -LiteralPath $LegacyRules).Path; $target; $journal; $Species }
    'Apply' { '--apply-policy'; $target; $journal }
    'Rollback' { '--rollback-policy'; $target; $journal }
}
& (Join-Path $PSScriptRoot 'Tests\test.ps1') -PolicyCommand $operation
