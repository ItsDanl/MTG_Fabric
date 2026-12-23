# Menu tour: opens every menu page, lobby and menu popup hidden and silent, photographs them and lists what broke,
# changed or looks wrong. No battlefield: match screens belong to the whole screenshot tour (tools\ui-tour.ps1).
#   .\tools\menu-tour.ps1                    all menus
#   .\tools\menu-tour.ps1 lobby -Size 1920   only the screens whose name starts with "menu-lobby", at one size
#   .\tools\menu-tour.ps1 -Approve           make the latest run the approved set
[CmdletBinding()]
param([string]$Only = '', [ValidateSet(1920, 1280)][int[]]$Size = @(1920, 1280), [switch]$Approve)
& "$PSScriptRoot\ui-tour.ps1" -Only "menu-$Only" -Size $Size -Approve:$Approve
exit $LASTEXITCODE
