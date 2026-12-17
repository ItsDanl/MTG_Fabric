# The opt-in local friends-build PlayMode roster. This helper never starts a process.
function Get-CommanderReleasePlan {
    param([Parameter(Mandatory)][string]$LogDirectory)

    $names = @(
        # Preserve the four stock smoke checks in the same PlayMode run.
        'VerticalSliceTest.SagittarsCanBlockTwice'
        'VerticalSliceTest.FloatingManaAndIntruderAlarm'
        'MenuTourTest.LongDecisionKeepsBothAnswersCompact'
        'VerticalSliceTest.AttacksAndBlocksThroughTheUi'
        # Real local Forge: one local player and three bots, not four human clients.
        'VerticalSliceTest.FourPlayerCommanderLifecycle'
        'VerticalSliceTest.FourPlayerInspectorStaysOnScreen(1280)'
        'VerticalSliceTest.FourPlayerInspectorStaysOnScreen(1920)'
        # Rendered fixtures: test layout, visibility, labels and local choice callbacks.
        'BattlefieldEliminationLayoutTest.EliminatingFirstOpponentDoesNotMoveEitherSeat'
        'CommanderSpotlightAnchorTests.OnlyCurrentStackEndpointsDraw(3)'
        'CommanderSpotlightAnchorTests.OnlyCurrentStackEndpointsDraw(4)'
        'CommanderWaitingLineTests.WaitingFollowsRailBetweenSnapshots(2)'
        'CommanderWaitingLineTests.WaitingFollowsRailBetweenSnapshots(20)'
        'CommanderPriorityFinishPlayModeTests.PriorityKeyReusesOneGrainAndResetsOnRelabel("End turn")'
        'CommanderPriorityFinishPlayModeTests.PriorityKeyReusesOneGrainAndResetsOnRelabel("Pass this turn")'
        'CommanderTurnBannerPlayModeTests.LivePreferenceClearsOnlyTheCommanderSweep(True)'
        'CommanderTurnBannerPlayModeTests.LivePreferenceClearsOnlyTheCommanderSweep(False)'
        'CommanderBackdropRowTests.TilesPreviewAndResetTheProfileWithoutChangingTheBoundDeck'
        'CommanderHeroIconRowTests.SettingsTilesPaintOnlyTheLocalPinWithoutRebuildingOrChangingTheLabel'
        'CommanderSleeveRowTests.LibraryPreviewsAndResetKeepStockBackUnchanged'
        'SettingsSearchMenuTests.SearchFiltersTheRealMenuAndSurvivesRedrawWithoutChangingPreferences'
    ) | ForEach-Object { "MTGFabric.Tests.$_" }

    # Unity Test Framework splits testFilter at ';' and applies each regex to the NUnit full name.
    # Escape embedded NUnit string quotes for the Windows command line without widening the regex.
    $filter = ($names | ForEach-Object { '\A' + [regex]::Escape($_).Replace('"', '\x22') + '\z' }) -join ';'
    $step = 'PlayMode-CommanderLocal'
    $resultPath = Join-Path $LogDirectory "$step.xml"
    [pscustomobject]@{
        Step = $step
        ResultPath = $resultPath
        Cases = $names
        Filter = $filter
        Options = "-runTests -testPlatform PlayMode -testResults ""$resultPath"" -testFilter ""$filter"""
    }
}

function Assert-CommanderReleaseResults {
    param(
        [Parameter(Mandatory)]$Plan,
        [Parameter(Mandatory)][xml]$Results
    )

    $run = $Results.DocumentElement
    if (!$run -or $run.Name -cne 'test-run' -or $run.GetAttribute('result') -cne 'Passed' -or
        $run.GetAttribute('passed') -cne [string]$Plan.Cases.Count -or
        $run.GetAttribute('failed') -cne '0' -or $run.GetAttribute('skipped') -cne '0' -or
        $run.GetAttribute('inconclusive') -cne '0') {
        throw 'Commander local PlayMode did not pass the full expected roster.'
    }
    $remaining = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $Plan.Cases) {
        if (!$remaining.Add($name)) { throw 'Duplicate case in the Commander local PlayMode roster.' }
    }
    foreach ($case in $run.SelectNodes('.//test-case')) {
        if ($case.GetAttribute('result') -cne 'Passed' -or !$remaining.Remove($case.GetAttribute('fullname'))) {
            throw 'Commander local PlayMode returned an unknown, repeated or non-passing case.'
        }
    }
    if ($remaining.Count) { throw "Commander local PlayMode omitted: $($remaining -join ', ')" }
}
