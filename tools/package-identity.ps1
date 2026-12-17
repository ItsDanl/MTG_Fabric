# Pure naming plan for the three release archives and their shared version.json.
function Get-FabricPackageIdentity {
    param(
        [Parameter(Mandatory)][string]$Date,
        [Parameter(Mandatory)][string]$GameVersion,
        [Parameter(Mandatory)][string]$ForgeCommit,
        [Parameter(Mandatory)][string]$JavaVersion,
        [ValidateScript({ $_ -cmatch '\Ar[a-z0-9]{1,15}\z' })][string]$EngineRevision
    )

    # A revision is an explicit artifact ID choice, not a change to Forge or Java.
    $forge = $ForgeCommit.Substring(0, 7)
    if ($EngineRevision) {
        if ($ForgeCommit -cnotmatch '\A[0-9a-f]{40}\z' -or $JavaVersion -cnotmatch '\A[0-9][0-9A-Za-z_.+-]{0,47}\z') {
            throw 'An engine revision requires an exact Forge commit and Java version.'
        }
        $forge += "-$EngineRevision"
    }
    $version = [ordered]@{ game = $GameVersion; engine = ('forge-{0}-java{1}' -f $forge, $JavaVersion) }
    [pscustomobject]@{
        Version = $version
        FullArchive = "MTG-Fabric-$Date.zip"
        GameArchive = "MTG-Fabric-game-$GameVersion.zip"
        EngineArchive = "MTG-Fabric-engine-$($version.engine).zip"
    }
}
