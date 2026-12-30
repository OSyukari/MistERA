#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet('Inspect','Prepare','Compile','Discover','Test','Menu','Shower','InventoryLink','Failure','Timeout','Verify','Session')]
    [string]$Action = 'Inspect',
    [ValidateRange(10,7200)][int]$TimeoutSeconds = 1800,
    [switch]$Benchmark,
    [ValidatePattern('\A[A-Za-z0-9_-]{1,64}\z')][string]$BenchmarkFixture = 'start01',
    [switch]$PendingInheritance,
    [switch]$UpgradeReload,
    [switch]$CharacterPreset,
    [switch]$SenseiPortrait,
    [switch]$PortraitHandlers,
    [switch]$NamedSaves,
    [switch]$BodyRegeneration,
    [switch]$SleepSpot,
    [switch]$SleepVisitors,
    [switch]$QuestionCommands,
    [switch]$CardDefinitions,
    [switch]$Anusphere,
    [switch]$DuelTouch,
    [switch]$EraArchetypes,
    [switch]$EraTokens,
    [switch]$Era05Rewrites,
    [switch]$EraCountLimits,
    [switch]$PlayerCards,
    [switch]$DuelRoster,
    [switch]$DuelSetup,
    [switch]$DuelNavigation,
    [switch]$DuelLoading,
    [switch]$CardArtCache,
    [switch]$DuelPortraits,
    [switch]$DuelPortraitLibrary,
    [switch]$HikariPortraits,
    [switch]$Indecenturion,
    [switch]$IndecenturionNarration,
    [switch]$PowerPatron,
    [switch]$Shaddoll,
    [switch]$Dragonmaid,
    [switch]$Argostars,
    [switch]$WaterKin,
    [switch]$Pinzhen,
    [switch]$Goblin,
    [switch]$EcM,
    [switch]$EraGeneric,
    [switch]$BlueArchive,
    [switch]$DuelArtImporter,
    [switch]$DuelDiagnostics,
    [switch]$DuelSexRequests,
    [switch]$DuelBodies,
    [switch]$MadMachine,
    [switch]$DuelBoardResponses,
    [switch]$OcgTextAndEffects,
    [switch]$DeckEditor,
    [switch]$CardFace,
    [switch]$DeckPreset,
    [switch]$DeckCopyName,
    [switch]$DeckCopyIme,
    [switch]$DeckCopyOverlay,
    [switch]$DeckFieldShortcuts,
    [switch]$RightClickNavigation,
    [switch]$EndboardEditor,
    [switch]$ComboParity,
    [switch]$ComboGpu,
    [switch]$Machina,
    [switch]$DebugRoomPhone,
    [switch]$PhoneHome,
    [switch]$HoverableText,
    [switch]$TournamentDecks,
    [switch]$DuelCommandMenu,
    [switch]$DuelRightClick,
    [switch]$DuelCardInfoFold,
    [switch]$DuelHistoryFold,
    [switch]$OcgHistory,
    [switch]$OcgHistoryView,
    [switch]$DuelPrompts,
    [switch]$DuelStatus,
    [switch]$DuelLiveCardDisplay,
    [switch]$MatEvents,
    [switch]$EraPendulum,
    [switch]$EraEventAudit,
    [switch]$SocialReactionP1,
    [switch]$SocialReactionP2,
    [switch]$SocialReactionP3,
    [switch]$ExpeditionBadges,
    [switch]$PrivacyJoinLabel,
    [switch]$NewsWatchVideo,
    [switch]$CommandExpEventD20,
    [switch]$RecentCommandTooltip,
    [ValidateRange(0,86400)][int]$QueueTimeoutSeconds = 1800
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if ($Benchmark -and $Action -ne 'Session') { throw 'Benchmark requires Session' }
if ($HikariPortraits -and ($Action -ne 'Session' -or $DuelPortraitLibrary -or $DuelPortraits)) { throw 'Hikari portraits require a separate Session' }
if (($DuelPortraits -or $DuelPortraitLibrary) -and $Action -ne 'Session') { throw 'Duel portrait fixtures require Session' }
$source = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
$root = 'E:\UnityProjects\MistEra_workspace'
. "$PSScriptRoot\WorkerPool.ps1"
$testName = 'DialogueGreetingTests.DialogueGreetingEvent_CoversResponsiveChecksAllGreetingStatesAndCallback'
if ($PendingInheritance) { $testName = 'CampaignInheritanceTests.PendingInheritance_SurvivesReloadAndConsumesOnce' }
if ($UpgradeReload) { $testName = 'UpgradeReloadTests.ReloadRestoresSuspendedActBeforeEitherResumePath' }
if ($CharacterPreset) { $testName = 'CharacterPresetTests.PresetNamesSurviveSaveAndReload' }
if ($SenseiPortrait) { $testName = 'SenseiPortraitTests.PresetUsesAppearanceAndPortraitFallback' }
if ($PortraitHandlers) {
    $portraitTests = @(
        'PortraitHandlerTests.GlobalVariants'
        'PortraitHandlerTests.LayeredComposites'
        'PortraitHandlerTests.MessageSwitchAndReopen'
        'PortraitHandlerTests.EquipmentQueuesLayerRefresh'
        'PortraitHandlerTests.RoomAfterEquipmentSnapshot'
        'PortraitHandlerTests.EquipmentWhileVisible'
        'PortraitHandlerTests.EquipmentWhileHidden'
        'PortraitHandlerTests.EquipmentRefreshInterrupted'
        'PortraitHandlerTests.HiddenTargetChangeSupersedesEquipmentRefresh'
    )
    $testName = $portraitTests[0]
}
if ($NamedSaves) { $testName = 'NamedSaveTests.PromptAndDeckNamesProtectExistingFiles' }
if ($BodyRegeneration) { $testName = 'BodyRegenerationTests.RegenerationIgnoresFinishedActsAndProtectsLiveWork' }
if ($SleepSpot) { $testName = 'SleepSpotTests.CompletedSpotWaitsOnlyForItsOwnPendingCallback' }
if ($SleepVisitors) { $testName = 'SleepSpotTests.BedtimeSearchIncludesAwakeVisitorsInSameRoom' }
if ($SocialReactionP1) {
    $testName = 'SocialReactionP1Tests.P1_1_TalkReceiverFallbackIsNotPositiveAgreement'
    $socialP1Filter = '^SocialReactionP1Tests\..+$'
}
if ($SocialReactionP2) {
    $testName = 'SocialReactionP2Tests.P2_1_TalkTopicsEventsAndMoodKojoValid'
    $socialP2Filter = '^SocialReactionP[12]Tests\..+$'
}
if ($SocialReactionP3) {
    $testName = 'SocialReactionP3Tests.P3_1_AllCharacterAttitudesHaveLocalizedNarrativeBeats'
    $socialP3Filter = '^SocialReactionP[123]Tests\..+$'
}
if ($ExpeditionBadges) {
    $testName = 'ExpeditionMemberBadgeTests.SleepingMemberInQueuedPartyShowsCombinedBadgeInOtherParty'
    $expeditionBadgesFilter = '^ExpeditionMemberBadgeTests\..+$'
}
if ($PrivacyJoinLabel) {
    $testName = 'PrivacyJoinLabelTests.PrivacyJoinLabel_UsesJoinDisplayNameAndInterpolatesDoer_ZhCn'
    $privacyJoinLabelFilter = '^PrivacyJoinLabelTests\..+$'
}
if ($NewsWatchVideo) {
    $testName = 'NewsWatchVideoTests.NewsItem_DefinesNewsExpEventConfig_AndEventsExistInDailyPool'
    $newsWatchVideoFilter = '^NewsWatchVideoTests\..+$'
}
if ($CommandExpEventD20) {
    $testName = 'CommandExpEventD20Tests.RefusedCommand_SkipsExpEvent_EvenWithFailurePoolOrAllowOnFailure'
    $commandExpEventD20Filter = '^CommandExpEventD20Tests\..+$'
}
if ($RecentCommandTooltip) {
    $testName = 'RecentCommandTooltipTests.RepeatedValidateCalls_DoNotAccumulateDuplicateTooltips'
    $recentCommandTooltipFilter = '^RecentCommandTooltipTests\..+$'
}
if ($QuestionCommands) {
    $testName = 'QuestionCommandExecutionChecks.SelectionBindsParticipantsAndContinuesWithoutRunningAP'
    $commandSuites = 'QuestionCommandExecutionChecks','QuestionCommandResolverChecks','QuestionCommandsUIChecks','QuestionCommandDataChecks'
    $commandFilter = '^(' + ($commandSuites -join '|') + ')\..+$'
}
if ($CardDefinitions) {
    $cardTests = @(
        'CardDefinitionTests.CardCatalogRoundTripAndTargetSelection'
        'DuelSetupTests.FatalReportIncludesMessageAndStack'
        'DuelSetupTests.ExplicitCharacterReferencesResolve'
        'DuelSetupTests.MissingCharacterLogsAndContinues'
        'DuelSetupTests.ShippedPresetsCreateDuelActors'
    )
    $testName = $cardTests[0]
}
if ($Anusphere -or $DuelTouch) {
    $testName = 'OcgAnusphereChecks.PresetDuel'
    $anusphereFilter = '^(?:Ocg(?:Anusphere|AnusphereTail|Negustar|NegastarSupport)Checks\..+|(?:OcgTouch|OcgTouchSnapshot|DuelTouchView|EraDuelTouch)Checks\..+|EraEventChecks\.Anusphere.+)$'
    if ($DuelTouch) {
        $anusphereFilter += '|^(?:Ocg(?:Argostars|CenturIon|DogmatikaBranded|EraGeneric|MadMachine|MindControl|Shaddoll|SkyStriker|Tentacle)Checks|DuelCanvasPrefabChecks|EraEventChecks|DuelStatusOverlayChecks)\..+$'
        $anusphereFilter += '|^(?:CardDefinitionTests\.CardCatalogRoundTripAndTargetSelection|EraPracticeChecks\.DuelCopiesKeepDistinctAnatomyAcrossGenderChangesAndReload|EraRosterChecks\.SharedBindingsSurviveReload|EraActorChecks\.MachineControlRemainsScoped)$'
    }
}
if ($Era05Rewrites) {
    if ($Action -ne 'Test' -or $EraArchetypes -or $MadMachine) { throw 'Use Test -Era05Rewrites alone' }
    $testName = 'EraEventChecks.MachineActionsAndRepeatBudgets'
    $rewriteSuites = 'EraEventChecks','OcgMadMachineChecks','OcgGoblinChecks','OcgDogmatikaBrandedChecks',
        'OcgExosisterCrysisterChecks','OcgCenturIonChecks','OcgPowerPatronChecks','OcgShaddollChecks',
        'OcgWaterKinChecks','OcgMIAChecks','OcgSealedToysChecks','OcgSugarRushChecks','OcgMindControlChecks',
        'OcgSlavelswarmChecks','OcgMatEventChecks','OcgSkyStrikerChecks',
        'OcgHolsteinChecks','OcgNegastarSupportChecks','OcgPaintingChecks','OcgIllusionEyesChecks',
        'OcgSlimeChecks','OcgKaikanjuChecks','OcgTentacleChecks','OcgOrcChecks',
        'OcgERANSOMChecks','OcgPossessionChecks','OcgMikankoChecks',
        'OcgSecretBeeChecks','OcgCorruptedMercenaryChecks','OcgGropingMagicianChecks',
        'OcgBestialLustChecks','OcgHarpieChecks','OcgAbyssActorChecks',
        'OcgSabbatriceChecks','OcgTripAromaChecks','OcgVaalmonicaChecks',
        'OcgConjuringChecks','OcgEraTraptrixChecks','OcgPredictionPrincessChecks',
        'OcgSuccubusGirlChecks','OcgSolfachordChecks','OcgSuckingStatueChecks',
        'OcgPhallicismChecks','OcgWakuranmaChecks','OcgDotZinChecks',
        'OcgDotAlcChecks','OcgClimaxMagicChecks',
        'OcgGrayLoveDollChecks','OcgParasiteChecks','OcgYouChecks',
        'OcgWombPrisonChecks','OcgHornytrickChecks','OcgFallenNekrozChecks',
        'OcgGroomRitualBeastChecks','OcgNonEraChecks',
        'OcgAnusphereChecks','OcgAnusphereTailChecks','OcgNegustarChecks','OcgRogueChecks'
    $rewriteFilter = '^(' + ($rewriteSuites -join '|') + ')\..+$'
}
if ($MatEvents) {
    $testName = 'OcgMatEventChecks.EraMatEventsUseApPreviewsAndSuccessOnlyKojo'
    $matFilter = '^(OcgMatEventChecks|EraEventChecks)\..+$'
}
if ($EraPendulum) {
    $testName = 'OcgEraPendulumCSpellChecks.ThirdEraPendulumActivatesAsContinuousSpellWhenPZonesFull'
    $pendulumFilter = '^(OcgEraPendulumCSpellChecks|OcgAbyssActorChecks|OcgClimaxMagicChecks|OcgEcMChecks|OcgMindControlChecks|OcgPredictionPrincessChecks|OcgSecretBeeChecks|OcgSolfachordChecks|OcgVaalmonicaChecks)\..+$'
}
if ($EraArchetypes) {
    $testName = 'OcgSealedToysChecks.ToyPreset'
    $archetypeFilter = '^(?:Ocg(SealedToys|SugarRush|MIA|Slime|Orc|Tentacle|B1Support|Painting|NegastarSupport|Slavelswarm|Rogue|Holstein|IllusionEyes|Kaikanju|MindControl)Checks\..+|DuelCanvasPrefabChecks\.HyperdimensionFramesRespectRitualSubtypeAndLiveTypeChanges\(.+\))$'
}
if ($PlayerCards) { $testName = 'CardDefinitionTests.PlayerAndPortableCards' }
if ($DuelSetup) { $testName = 'EraPracticeChecks.DuelSetupMemoryAndControls' }
if ($DuelNavigation) { $testName = 'EraSaveChecks.DuelNavigationKeepsReturnPrefabsAfterClosingCanvas' }
if ($EraCountLimits) {
    if ($Action -ne 'Test' -or @($PSBoundParameters.Values | Where-Object { $_ -is [switch] -and $_.IsPresent }).Count -gt 1) {
        throw 'Use Test -EraCountLimits alone'
    }
    $limitTests = @(
        'OcgScriptAnalysisChecks.CountLimitsAreScopedToOneCardName'
        'OcgTripAromaChecks.CrossArchetypeLimitsAreIndependent'
    )
    $testName = $limitTests[0]
}
if ($DuelLoading -or $CardArtCache) {
    $loadingTests = @(
        'CardArtCacheChecks.ImportScanHandlesStallsProgressAndFailure'
        'CardArtCacheChecks.ImportBuildReturnsWhileWorkerDrains'
        'CardArtCacheChecks.ImportChecksFreshnessWithoutCleaningUnusedFiles'
        'CardArtCacheChecks.DeckRefreshSurvivesUnresolvedPortraitAndMissingImage'
        'CardArtCacheChecks.MissingDuelPortraitRestoresCardFaceOnBothCopiesAndReopen'
    )
    if ($DuelLoading) { $loadingTests += @(
        'DuelCanvasPrefabChecks.DuelLoadingScreenUsesDiagonalCardAndResetsForCampaignLoads'
        'DuelCanvasPrefabChecks.DuelPortraitLoadingFinishesEmptyRosterAndUnwindsInterruptedHandlers'
        'DuelCanvasPrefabChecks.PortraitFolderPreparationYieldsAndPublishesOnlyCurrentResults'
        'DuelCanvasPrefabChecks.StagedBoardReusesPreparedTilesOnFirstDraw'
        'EraSaveChecks.DuelNavigationKeepsReturnPrefabsAfterClosingCanvas'
        'EraPracticeChecks.DuelSetupMemoryAndControls'
        'EraRosterChecks.SharedBindingsSurviveReload'
    ) }
    $testName = $loadingTests[0]
}
if ($DuelRoster) { $testName = 'EraRosterChecks.SharedBindingsSurviveReload' }
if ($Indecenturion) { $testName = 'EraRosterChecks.IndecenturionEffects' }
if ($IndecenturionNarration) {
    if ($Action -ne 'Test' -or @($PSBoundParameters.Keys | Where-Object { $_ -notin 'Action','IndecenturionNarration','TimeoutSeconds' }).Count) {
        throw 'Use Test -IndecenturionNarration alone'
    }
    $testName = 'EraEventChecks.TrudeaEndPhaseFiltersBothPoolsBeforeNarration'
    $knightFilter = '^(OcgCenturIonChecks\.Indecenturion_|EraEventChecks\.(PrimeraMilk|Indecenturion|TrudeaEndPhase|BrandRolls)).+$'
}
if ($PowerPatron) { $testName = 'OcgPowerPatronChecks' }
if ($Shaddoll) { $testName = 'OcgShaddollChecks' }
if ($Dragonmaid) { $testName = 'OcgDragonmaidChecks' }
if ($Argostars) { $testName = 'OcgArgostarsChecks' }
if ($WaterKin) { $testName = 'OcgWaterKinChecks' }
if ($Pinzhen) { $testName = 'OcgPinzhenChecks' }
if ($Goblin) { $testName = 'OcgGoblinChecks' }
if ($EcM) { $testName = 'OcgEcMChecks' }
if ($EraGeneric) { $testName = 'OcgEraGenericChecks' }
if ($EraTokens) {
    $testName = 'OcgTrinityChecks.IchikaTokenXyz'
    $tokenFilter = '^Ocg(Trinity|DogmatikaBranded|EraGeneric|MIA|Holstein|WombPrison|MindControl|SkyStriker|Goblin|EvilTwin|SugarRush|Phallicism)Checks\..+$'
}
if ($BlueArchive) { $testName = 'OcgBlueArchiveChecks.PresetDuels' }
if ($EraEventAudit) { $testName = 'EraAudit_AliveLiveWinChecks.Alive_NarrationOnly_All8Events_Succeed' }
if ($DuelArtImporter) { $testName = 'OcgModAndImporterChecks.DuelArtImporterMultiSourceAndMasterDuel' }
if ($DuelDiagnostics) { $testName = 'EraPracticeChecks.DuelDiagnostics' }
if ($DuelSexRequests) { $testName = 'EraEventChecks.DuelSexRequestsIgnoreCoverageAndForceAcceptance' }
if ($DuelBoardResponses) { $testName = 'EraSaveChecks.DuelBoardResponses' }
if ($OcgTextAndEffects) { $testName = 'CardDefinitionTests.OcgTextAndEffects' }
if ($DeckEditor) { $testName = 'CardDefinitionTests.DeckEditorCopyLimitsAndControls' }
if ($CardFace) { $testName = 'CardDefinitionTests.CardFaceAndArtwork' }
if ($DeckPreset) { $testName = 'CardDefinitionTests.DeckPresetPersistence' }
if ($DeckCopyName) { $testName = 'CardDefinitionTests.DeckCopyNameBackspace' }
if ($DeckCopyIme) { $testName = 'CardDefinitionTests.DeckCopyNameComposition' }
if ($DeckCopyOverlay) { $testName = 'CardDefinitionTests.DeckCopyOverlay' }
if ($DeckFieldShortcuts) { $testName = 'CardDefinitionTests.DeckFieldShortcuts' }
if ($RightClickNavigation) { $testName = 'CardDefinitionTests.RightClickNavigation' }
if ($EndboardEditor) { $testName = 'CardDefinitionTests.EndboardEditor' }
if ($ComboParity) { $testName = 'CardDefinitionTests.DuelLabOpeningParity' }
if ($DebugRoomPhone) { $testName = 'RemoteCommunicationTests.DebugRoomStart_GrantsOneCellphoneOnlyInDebugRoom' }
if ($PhoneHome) { $testName = 'PhoneHomeChecks.SceneTilesSurviveNavigation' }
if ($ComboGpu) { $testName = 'CardDefinitionTests.ComboGpuParity' }
if ($Machina) { $testName = 'CardDefinitionTests.MachinaCards' }
if ($HoverableText) { $testName = 'EraSaveChecks.HoverableTextBeforeStart' }
if ($TournamentDecks) { $testName = 'OcgTournamentChecks' }
if ($DuelCommandMenu) { $testName = 'DuelCanvasPrefabChecks.DuelCommandMenuIntegratesDismissAndStaysFullyVisibleAcrossDecisionStates' }
if ($DuelRightClick) { $testName = 'DuelCanvasPrefabChecks.DuelRightClickCancelsOpenDecisionDoesNotFoldMandatoryAndUnfoldsFoldedDecision' }
if ($DuelCardInfoFold) { $testName = 'DuelCanvasPrefabChecks.DuelCardInfoFoldsOnExitAndReopensOnlyForHighlightedCardOrPanel' }
if ($DuelHistoryFold) { $testName = 'DuelCanvasPrefabChecks.DuelHistoryColumnFoldsToDeckHeightAndExpandsOnHover' }
if ($OcgHistory) { $testName = 'OcgHistoryChecks.VerifyHistory' }
if ($OcgHistoryView) { $testName = 'DuelCanvasPrefabChecks.OcgHistoryPresentation' }
if ($DuelPrompts) { $testName = 'DuelCanvasPrefabChecks.DuelPrompts' }
if ($DuelLiveCardDisplay) { $testName = 'DuelCanvasPrefabChecks.DuelCardViewAndDetailsReflectLiveOcgCardState' }
$sync = "$PSScriptRoot\Sync-MistEra.ps1"
if ($MadMachine) {
    if ($Action -ne 'Test' -or $DuelBodies -or $DuelStatus -or $BlueArchive) { throw 'Use Test -MadMachine alone' }
    $testName = 'EraEventChecks.MachineActionsAndRepeatBudgets'
    $machineFilter = '^(OcgMadMachineChecks|EraEventChecks)\..+$|^EraActorChecks\.MachineControlRemainsScoped$'
}
if ($DuelBodies) {
    if ($Action -ne 'Test' -or $DuelStatus -or $BlueArchive) { throw 'Use Test -DuelBodies alone' }
    $bodyTests = @(
        'EraPracticeChecks.DuelCopiesKeepDistinctAnatomyAcrossGenderChangesAndReload'
        'EraEventChecks.DuelStatusesAffectOnlyOneCopyAndClearWithoutAdvancingTime'
        'EraEventChecks.EmptyDuelInventoryDefaultsToClothedAndUsesCardOutfitUntilNaked'
        'EraRosterChecks.SharedBindingsSurviveReload'
        'EraEventChecks.DuelSexRequestsIgnoreCoverageAndForceAcceptance'
    )
    $testName = $bodyTests[0]
    $bodyFilter = '^(' + (($bodyTests | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$'
}
if ($DuelStatus) {
    if ($Action -ne 'Test') { throw 'DuelStatus requires Test' }
    $testName = 'OcgStatusChecks.InspectDuel'
    $statusFilter = '^(OcgStatusChecks|OcgScriptAnalysisChecks|DuelStatusOverlayChecks|OcgHistoryChecks)\..+$|^DuelCanvasPrefabChecks\.(DuelPrompts|DuelCardViewAndDetailsReflectLiveOcgCardState|DuelPrefabsHaveCleanScriptsWiredFieldsAndUniqueOptionIds|DuelCardInfoFoldsOnExitAndReopensOnlyForHighlightedCardOrPanel|OcgHistoryPresentation)$'
}

function Get-ProtectionStamp {
    # Compare metadata without reading personal file contents or saving filenames.
    $hash = [Security.Cryptography.IncrementalHash]::CreateHash('SHA256')
    $stamps = [ordered]@{}
    try {
        foreach ($dir in @('Assets','Data','Packages','ProjectSettings','FontAssets','Presets','Save','Mods','DebugDumps',
                           "$env:USERPROFILE\AppData\LocalLow\Silent Forest\Mist Era")) {
            if (![IO.Path]::IsPathRooted($dir)) { $dir = "$source\$dir" }
            $key = Split-Path -Leaf $dir
            if (![IO.Directory]::Exists($dir)) { $stamps[$key] = 'absent'; continue }
            $entries = [IO.DirectoryInfo]::new($dir).GetFiles('*',[IO.SearchOption]::AllDirectories)
            foreach ($file in ($entries | Sort-Object FullName)) {
                $hash.AppendData([Text.Encoding]::UTF8.GetBytes("$($file.FullName)|$($file.Length)|$($file.LastWriteTimeUtc.Ticks)"))
            }
            $stamps[$key] = [Convert]::ToHexString($hash.GetHashAndReset())
        }
        $stamps
    } finally { $hash.Dispose() }
}

function Set-ProjectIdentity {
    $path = "$project\ProjectSettings\ProjectSettings.asset"
    $settings = [IO.File]::ReadAllText($path)
    foreach ($pair in @(@('companyName','Silent Forest','MistEraAutomation'),@('productName','Mist Era',$worker))) {
        $pattern = '(?m)^  '+$pair[0]+': ('+$pair[1]+'|'+$pair[2]+')(?=\r?$)'
        if ([regex]::Matches($settings,$pattern).Count -ne 1) { throw "Unexpected $($pair[0])" }
        $settings = $settings -replace $pattern,("  "+$pair[0]+': '+$pair[2])
    }
    $temp = "$root\$([guid]::NewGuid()).tmp"
    [IO.File]::WriteAllText($temp,$settings)
    [IO.File]::Move($temp,$path,$true)
    if (Select-String -Path "$project\ProjectSettings\UnityConnectSettings.asset" -Pattern 'm_Enabled: 1') {
        throw 'Unity services enabled'
    }
    foreach ($pkg in ([xml](Get-Content -Raw "$project\Assets\packages.config")).packages.package) {
        if (!(Test-Path -LiteralPath "$project\Assets\Packages\$($pkg.id).$($pkg.version)" -PathType Container)) {
            throw "Missing NuGet package $($pkg.id)"
        }
    }
    $adapter = "$project\Assets\Editor\MistEraAutomation"
    [void][IO.Directory]::CreateDirectory($adapter)
    foreach ($name in 'AutomationEntry','UiProbe','Fixture','PlaySession','LogProbe','RenderProbe') {
        [IO.File]::Copy("$PSScriptRoot\Editor\$name.cs.template",$temp)
        [IO.File]::Move($temp,"$adapter\$name.cs",$true)
    }
    foreach ($dir in 'Save','Mods','DebugDumps','UserSettings') { [void][IO.Directory]::CreateDirectory("$project\$dir") }
    # Unity 6000.3 can enter PlayMode before SearchInit creates its default Assets index.
    # Seed the same definition generated by EditMode, leaving existing indexes intact.
    $index = "$project\UserSettings\Search.index"
    if (![IO.File]::Exists($index)) {
        $definition = @{
            name='Assets'; roots=@('Assets'); includes=@(); excludes=@('Assets/Temp/','Assets/External/')
            options=@{types=$true; properties=$true; extended=$false; dependencies=$true}
            baseScore=999
        }
        [IO.File]::WriteAllText($temp, ($definition | ConvertTo-Json -Depth 3))
        [IO.File]::Move($temp, $index)
    }
}

function Install-BurstProbe {
    $path = "$project\Assets\Scripts\System\scr_UpdateHandler.cs"
    $body = [IO.File]::ReadAllText($path)
    $anchors = [ordered]@{
        'private IEnumerator SingleUpdate()' = 'private IEnumerator MeasuredRoutine()'
        'cnManager.FreeUpdateOneStep(ref totalUpdateTime, ref updateTime, 3, 3);' = 'steps++;'
        'cnManager.FreeUpdateOneStep(ref totalUpdateTime, ref updateTime, 2, 0);' = 'npc++;'
    }
    foreach ($key in $anchors.Keys) {
        if ([regex]::Matches($body,[regex]::Escape($key)).Count -ne 1) { throw "Simulation boundary changed: $key" }
        $replacement = $anchors[$key]
        if ($key.StartsWith('cnManager')) { $replacement = "$key $replacement" }
        $body = $body.Replace($key,$replacement)
    }
    $temp = "$root\$([guid]::NewGuid()).tmp"
    [IO.File]::WriteAllText($temp,$body + [Environment]::NewLine + [IO.File]::ReadAllText("$PSScriptRoot\Editor\Burst.cs.template"))
    [IO.File]::Move($temp,$path,$true)
}

function Assert-EditorIdle {
    foreach ($instance in Get-CimInstance Win32_Process -Filter "Name='Unity.exe'") {
        if (!$instance.CommandLine -or ($instance.CommandLine.Replace('/','\')).Contains($project,[StringComparison]::OrdinalIgnoreCase)) {
            throw "Unverified or busy Editor PID $($instance.ProcessId)"
        }
    }
}

function Invoke-EditorStep([string]$Step) {
    Assert-EditorIdle
    $identity = Get-Content "$project\ProjectSettings\ProjectSettings.asset"
    if ($identity -cnotcontains '  companyName: MistEraAutomation' -or $identity -cnotcontains "  productName: $worker") {
        throw 'Unexpected workspace identity'
    }
    $log = "$run\$Step.log"
    $xml = "$run\$Step.xml"
    $info = [Diagnostics.ProcessStartInfo]::new($editor)
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.WorkingDirectory = $project
    $info.Environment['MISTERA_PROJECT'] = $project
    $info.Environment['MISTERA_PROFILE'] = $profilePath
    $info.Environment['UPM_CACHE_ROOT'] = "$workerDir\Cache\UPM"
    $info.Environment['GIT_TERMINAL_PROMPT'] = '0'
    $arguments = @('-batchmode','-nographics','-projectPath',$project,'-logFile',$log,
                   '-disable-assembly-updater')
    if ($Step -eq 'Session') {
        $info.Environment['MISTERA_RUN'] = $run
        $arguments = @($arguments | Where-Object { $_ -ne '-nographics' })
        $arguments += @('-executeMethod','MistEraAutomation.PlaySession.Start')
    } elseif ($Step -eq 'Test') {
        if ($ComboGpu -or $PortraitHandlers) { $arguments = @($arguments | Where-Object { $_ -ne '-nographics' }) }
        $exact = '^'+[regex]::Escape($testName)+'$'
        if ($CardDefinitions) { $exact = '^(?:' + (($cardTests | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$' }
        if ($PortraitHandlers) { $exact = '^(?:' + (($portraitTests | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$' }
        if ($EraCountLimits) { $exact = '^(?:' + (($limitTests | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$' }
        if ($QuestionCommands) { $exact = $commandFilter }
        if ($SocialReactionP1) { $exact = $socialP1Filter }
        if ($SocialReactionP2) { $exact = $socialP2Filter }
        if ($SocialReactionP3) { $exact = $socialP3Filter }
        if ($ExpeditionBadges) { $exact = $expeditionBadgesFilter }
        if ($PrivacyJoinLabel) { $exact = $privacyJoinLabelFilter }
        if ($NewsWatchVideo) { $exact = $newsWatchVideoFilter }
        if ($CommandExpEventD20) { $exact = $commandExpEventD20Filter }
        if ($RecentCommandTooltip) { $exact = $recentCommandTooltipFilter }
        if ($DuelLoading -or $CardArtCache) { $exact = '^(?:' + (($loadingTests | ForEach-Object { [regex]::Escape($_) }) -join '|') + ')$' }
        if ($DuelStatus) { $exact = $statusFilter }
        if ($DuelBodies) { $exact = $bodyFilter }
        if ($MadMachine) { $exact = $machineFilter }
        if ($IndecenturionNarration) { $exact = $knightFilter }
        if ($EraArchetypes) { $exact = $archetypeFilter }
        if ($EraTokens) { $exact = $tokenFilter }
        if ($Era05Rewrites) { $exact = $rewriteFilter }
        if ($MatEvents) { $exact = $matFilter }
        if ($EraPendulum) { $exact = $pendulumFilter }
        if ($Anusphere -or $DuelTouch) { $exact = $anusphereFilter }
        if ($BlueArchive) { $exact = '^Ocg(BlueArchive|Millennium|Trinity|Gehenna)(Deck)?Checks\..+$' }
        if ($EraEventAudit) { $exact = '^EraAudit_.+Checks\..+$' }
        $arguments += @('-runTests','-testPlatform','EditMode','-testFilter',$exact,'-testResults',$xml)
    } else {
        $method = if ($Step -eq 'Timeout') { 'Compile' } else { $Step }
        $arguments += @('-executeMethod',"MistEraAutomation.Entry.$method")
    }
    foreach ($arg in $arguments) { $info.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($info)
    $result = [ordered]@{ step=$Step; pid=$process.Id; started=[datetime]::UtcNow; status='Running'; log=$log }
    try {
        $limit = if ($Step -eq 'Timeout') { 100 } else { 1000*$TimeoutSeconds }
        if ($Benchmark) {
            $deadline = [datetime]::UtcNow.AddMilliseconds($limit)
            while (!(Test-Path "$run\ready.json") -and !$process.HasExited -and [datetime]::UtcNow -lt $deadline) {
                Start-Sleep -Milliseconds 250
            }
            if (!$process.HasExited -and (Test-Path "$run\ready.json")) {
                try { & "$PSScriptRoot\Measure-Burst.ps1" -RunId $id -Deadline $deadline -RunnerLock $lock -FixtureId $BenchmarkFixture }
                catch {
                    $result.status = 'BenchmarkFailed'
                    [void]$process.WaitForExit(15000)
                    throw
                }
            }
            $limit = [int][math]::Max(0.0,($deadline - [datetime]::UtcNow).TotalMilliseconds)
        }
        if (!$process.WaitForExit($limit)) {
            $result.status = 'Timeout'
            $process.Kill($true)
            if (!$process.WaitForExit(15000)) { throw 'Editor termination unconfirmed' }
            throw "Timeout during $Step"
        }
        $body = [IO.File]::ReadAllText($log)
        if ($Benchmark -and $process.ExitCode -eq 0 -and !(Test-Path "$run\burst.json")) {
            throw 'Missing benchmark evidence'
        }
        if ($body -match 'error CS\d+|Scripts have compiler errors') { $result.status = 'CompileFailed' }
        elseif ($body -match 'MISTERA_FAIL') { $result.status = 'AdapterFailed' }
        elseif ($process.ExitCode -ne 0) {
            $result.status = if ($body -match 'No valid Unity Editor license|Licensing.*Failed to activate') {
                'LicensingFailed'
            } elseif (Test-Path $xml) { 'TestFailed' } else { 'EditorFailed' }
        }
        if ($result.status -ne 'Running') {
            throw "Unity failed during $Step. See $log"
        }
        if ($Step -eq 'Test') {
            [xml]$doc = Get-Content -Raw $xml
            $cases = $doc.SelectNodes('//test-case')
            $expected = @($testName)
            if ($PortraitHandlers) { $expected = $portraitTests }
            if ($EraTokens) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $tokenFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                foreach ($name in 'IchikaTokenXyz','EraTokenOverlay','EraTokenZoneChanges','BrandTokenOnOpponentFieldSupportsQuemAndSabbat',
                    'CopiedGenderFollowsSourceAtCreationAndLaterChangesStayLocal','CaptureConvertsOpponentEraTokenBeforeReturningIt',
                    'ConvertsEraTokenAndKeepsItsIdentity') {
                    if (!($expected -clike "*.$name*")) { throw "Missing token test $name" }
                }
            }
            if ($EraCountLimits) { $expected = $limitTests }
            if ($QuestionCommands) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $commandFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                foreach ($suite in $commandSuites) {
                    if (!($expected -clike "$suite.*")) { throw "Missing $suite tests" }
                }
            }
            if ($SocialReactionP1) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $socialP1Filter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 7) { throw 'Incomplete SocialReactionP1Tests discovery' }
            }
            if ($SocialReactionP2) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $socialP2Filter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 12) { throw 'Incomplete SocialReactionP1/P2 discovery' }
            }
            if ($SocialReactionP3) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $socialP3Filter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 16) { throw 'Incomplete SocialReactionP1/P2/P3 discovery' }
            }
            if ($ExpeditionBadges) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $expeditionBadgesFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 5) { throw 'Incomplete ExpeditionMemberBadgeTests discovery' }
            }
            if ($PrivacyJoinLabel) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $privacyJoinLabelFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 3) { throw 'Incomplete PrivacyJoinLabelTests discovery' }
            }
            if ($NewsWatchVideo) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $newsWatchVideoFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 3) { throw 'Incomplete NewsWatchVideoTests discovery' }
            }
            if ($CommandExpEventD20) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $commandExpEventD20Filter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 8) { throw 'Incomplete CommandExpEventD20Tests discovery' }
            }
            if ($RecentCommandTooltip) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $recentCommandTooltipFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 3) { throw 'Incomplete RecentCommandTooltipTests discovery' }
            }
            if ($DuelLoading -or $CardArtCache) { $expected = $loadingTests }
            if ($IndecenturionNarration) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$') { $Matches[1] }
                } | Where-Object { $_ -cmatch $knightFilter })
                if ($expected.Count -lt 28 -or $expected -cnotcontains $testName -or
                    @($expected -clike 'OcgCenturIonChecks.Indecenturion_BeastKnight*').Count -lt 6 -or
                    @($expected -clike 'OcgCenturIonChecks.Indecenturion_TrudeaEndPhase*').Count -lt 5) {
                    throw 'Incomplete Indecenturion narration discovery'
                }
            }
            if ($Era05Rewrites) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $rewriteFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                foreach ($suite in $rewriteSuites) {
                    if (!($expected -clike "$suite.*")) { throw "Missing $suite tests" }
                }
            }
            if ($Anusphere -or $DuelTouch) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $anusphereFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                foreach ($suite in 'OcgAnusphereChecks','OcgAnusphereTailChecks','OcgNegustarChecks','OcgNegastarSupportChecks','EraEventChecks','OcgTouchChecks','OcgTouchSnapshotChecks','DuelTouchViewChecks','EraDuelTouchChecks') {
                    if (!($expected -clike "$suite.*")) { throw "Missing $suite tests" }
                }
            }
            if ($EraArchetypes) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $archetypeFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                foreach ($module in 'SealedToys','SugarRush','MIA','Slime','Tentacle','B1Support','Painting','NegastarSupport','Slavelswarm','Rogue','Holstein','IllusionEyes','Kaikanju','MindControl') {
                    if (!($expected -clike "Ocg${module}Checks.*")) { throw "Missing $module tests" }
                }
            }
            if ($CardDefinitions) { $expected = $cardTests }
            if ($DuelBodies) { $expected = $bodyTests }
            if ($MadMachine) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $machineFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 19 -or $expected -cnotcontains $testName -or
                    $expected -cnotcontains 'EraActorChecks.MachineControlRemainsScoped' -or
                    $expected -cnotcontains 'OcgMadMachineChecks.MadMachine_FullHostPlayout_NoScriptErrors') {
                    throw 'Incomplete MadMachine discovery'
                }
            }
            if ($DuelStatus) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $statusFilter) {
                        $_.Substring('MISTERA_TEST '.Length)
                    }
                })
                if ($expected.Count -lt 17 -or $expected -cnotcontains $testName) { throw 'Incomplete duel status discovery' }
            }
            if ($BlueArchive) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (Ocg(BlueArchive|Millennium|Trinity|Gehenna)(Deck)?Checks\..+)$') { $Matches[1] }
                })
                $minimum = @{ Millennium = 13; Trinity = 18; Gehenna = 14 }
                foreach ($school in $minimum.Keys) {
                    if (@($expected -clike "Ocg${school}DeckChecks.*").Count -lt 3) {
                        throw "Incomplete $school opening route discovery"
                    }
                    if (@($expected -clike "Ocg${school}Checks.*").Count -lt $minimum[$school]) {
                        throw "Incomplete $school test discovery"
                    }
                }
            }
            if ($EraEventAudit) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (EraAudit_.+Checks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 1) { throw 'Incomplete EraEventAudit discovery' }
            }
            if ($testName -ceq 'OcgArgostarsChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgArgostarsChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 7 -or $expected -cnotcontains 'OcgArgostarsChecks.PresetDeck_Catalog_Localization_And_Events_AreValid') {
                    throw 'Incomplete Argostars discovery'
                }
            }
            if ($testName -ceq 'OcgDragonmaidChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgDragonmaidChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 8) { throw 'Incomplete Dragonmaid discovery' }
            }
            if ($testName -ceq 'OcgWaterKinChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgWaterKinChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 6) { throw 'Incomplete WaterKin discovery' }
            }
            if ($testName -ceq 'OcgPinzhenChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgPinzhenChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 6) { throw 'Incomplete Pinzhen discovery' }
            }
            if ($testName -ceq 'OcgEcMChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgEcMChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 6) { throw 'Incomplete EcM discovery' }
            }
            if ($testName -ceq 'OcgEraGenericChecks') {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    if ($_ -cmatch '^MISTERA_TEST (OcgEraGenericChecks\..+)$') { $Matches[1] }
                })
                if ($expected.Count -lt 7) { throw 'Incomplete EraGeneric discovery' }
            }
            if ($EraPendulum) {
                $expected = @(Get-Content -LiteralPath "$run\Discover.log" | ForEach-Object {
                    # The second match captures only the class in group 1. Compare the full test name.
                    if ($_ -cmatch '^MISTERA_TEST (.+)$' -and $Matches[1] -cmatch $pendulumFilter) { $Matches[0] }
                })
                if ($expected.Count -lt 6) { throw 'Incomplete EraPendulum discovery' }
            }
            if ($cases.Count -ne $expected.Count -or $doc.DocumentElement.result -ne 'Passed' -or
                @($cases | Where-Object { $_.result -ne 'Passed' }).Count -or
                (Compare-Object -CaseSensitive $expected @($cases | ForEach-Object { $_.fullname }))) {
                throw "Unexpected test result. See $xml"
            }
            $result.test = $testName
            if ($CardDefinitions) { $result.test = $cardTests }
            if ($EraCountLimits -or $EraTokens -or $PortraitHandlers) { $result.test = $expected }
            if ($QuestionCommands -or $SocialReactionP1 -or $SocialReactionP2 -or $SocialReactionP3 -or $ExpeditionBadges -or $PrivacyJoinLabel -or $NewsWatchVideo -or $CommandExpEventD20 -or $RecentCommandTooltip) { $result.test = $expected }
            if ($DuelLoading -or $CardArtCache) { $result.test = $expected }
            if ($DuelBodies) { $result.test = $bodyTests }
            if ($MadMachine -or $Era05Rewrites -or $IndecenturionNarration -or $MatEvents) { $result.test = $expected }
        } else {
            if ($body -notmatch 'MISTERA_ISOLATED' -or $body -notmatch "MISTERA_OK $Step\b") { throw "Missing evidence in $log" }
            if ($Step -eq 'Discover') {
                if ($body -notmatch 'MISTERA_OK Discover count=([1-9]\d*)') { throw 'No tests discovered' }
                $result.discovered = [int]$Matches[1]
                if (!$body.Contains("MISTERA_TEST $testName")) { throw 'Expected test absent' }
                if ($DuelBodies) {
                    $found = @($body -split '\r?\n' | ForEach-Object {
                        if ($_ -cmatch '^MISTERA_TEST (.+)$') { $Matches[1] }
                    } | Where-Object { $_ -cmatch $bodyFilter })
                    if ($found.Count -ne $bodyTests.Count -or (Compare-Object -CaseSensitive $bodyTests $found)) {
                        throw 'Incomplete duel body discovery'
                    }
                }
            }
        }
        $result.status = 'Passed'
    } finally {
        if ($result.status -eq 'Running') { $result.status = 'EvidenceMissingOrInvalid' }
        if (!$process.HasExited) {
            try { $process.Kill($true); [void]$process.WaitForExit(15000) }
            catch { Write-Warning $_ }
        }
        if ($process.HasExited) { $result.exitCode = $process.ExitCode }
        else { $result.status = 'TerminationUnconfirmed' }
        $result.ended = [datetime]::UtcNow
        $process.Dispose()
        $result | ConvertTo-Json | Set-Content "$run\$Step.json"
        [pscustomobject]$result
    }
}

if ($source -ne 'E:\UnityProjects\MistEra') { throw 'Unexpected checkout' }
foreach ($path in @($source,$root)) { Assert-PlainPath $path }
$versionText = Get-Content -Raw "$source\ProjectSettings\ProjectVersion.txt"
if ($versionText -notmatch 'm_EditorVersionWithRevision: ([\w.]+) \(([a-f0-9]+)\)') { throw 'Missing Unity revision' }
$version = $Matches[1]
$revision = $Matches[2]
$editor = "D:\Unity\Editors\$version\Editor\Unity.exe"
if ((Get-Item $editor).VersionInfo.ProductVersion -ne "$($version)_$revision") { throw 'Wrong Unity version' }
$framework = (Get-Content -Raw "$source\Packages\manifest.json" | ConvertFrom-Json).dependencies.'com.unity.test-framework'
if ($framework -ne (Get-Content -Raw "$source\Packages\packages-lock.json" | ConvertFrom-Json).dependencies.'com.unity.test-framework'.version) {
    throw 'Test Framework lock mismatch'
}
$editors = @(Get-Process -Name Unity -ErrorAction SilentlyContinue)
[pscustomobject]@{Editor=$editor; Revision=$revision; Framework=$framework; FreeGB=[math]::Round((Get-PSDrive E).Free/1GB,1); Running=@($editors | ForEach-Object Id)}
$lease = Enter-WorkerPool -Exclusive $Benchmark -WaitSeconds $QueueTimeoutSeconds
try {
    $worker = $lease.Name
    $workerDir = $lease.Directory
    $lock = $lease.Gate
    $editors = $lease.Editors
    $project = "$workerDir\Project"
    $profilePath = "$env:USERPROFILE\AppData\LocalLow\MistEraAutomation\$worker"
    Write-Host "Worker $worker"
    foreach ($path in @($project,$profilePath,"$workerDir\Cache\UPM")) { Assert-PlainPath $path }
    Assert-EditorIdle
    if ($Action -eq 'Inspect') { & $sync -Inspect -Worker $worker; return }
    foreach ($name in 'Runs','Reports','Fixtures','Validation','Baselines') {
        Assert-PlainPath "$root\$name"
        [void][IO.Directory]::CreateDirectory("$root\$name")
    }
    $id = [guid]::NewGuid().ToString('N')
    $run = "$root\Runs\$id"
    [void][IO.Directory]::CreateDirectory($run)
    Write-Host "Run $run"
    $before = Get-ProtectionStamp
    $status = 'Failed'
    $snapshot = $null
    $failure = $null
    try {
        Assert-EditorIdle
        $summary = & $sync -Worker $worker -RunnerLock $lease.Lock -InspectionCore:($DuelStatus -or $EcM -or $EraArchetypes -or $EraTokens -or $Era05Rewrites -or $MadMachine -or $Anusphere -or $DuelTouch -or $MatEvents -or $EraPendulum) -DuelPortraits:$DuelPortraits -DuelPortraitLibrary:$DuelPortraitLibrary -HikariPortraits:$HikariPortraits
        $snapshot = $summary.Snapshot
        $summary | ConvertTo-Json | Set-Content "$run\Sync.json"
        $summary
        Set-ProjectIdentity
        if ($Benchmark) { Install-BurstProbe }
        $steps = switch ($Action) {
            'Verify' { 'Compile','Discover','Test','Shower','Menu' }
            'Test' { 'Discover','Test' }
            'Prepare' { }
            default { $Action }
        }
        foreach ($step in $steps) { Invoke-EditorStep $step }
        $status = 'Passed'
    } catch {
        $failure = $_.Exception.Message
        throw
    } finally {
        $after = Get-ProtectionStamp
        $lost = @($editors | Where-Object HasExited | ForEach-Object Id)
        $differences = @($before.Keys | Where-Object { $before[$_] -ne $after[$_] })
        $protected = !$differences.Count -and !$lost.Count
        if (!$protected) { $status = 'Inconclusive' }
        [ordered]@{action=$Action; run=$run; status=$status; version=$version; revision=$revision; framework=$framework;
            worker=$worker; snapshot=$snapshot; failure=$failure
            before=$before; after=$after; changedRoots=$differences; exitedEditors=$lost; originalEditors=@($editors | ForEach-Object Id)} |
            ConvertTo-Json | Set-Content "$root\Reports\$id.json"
        if (!$protected) {
            $message = 'Protected metadata or Editor state changed during run. Investigate before retrying.'
            if ($failure) { Write-Warning $message } else { throw $message }
        }
    }
} finally { $lease.Lock.Dispose(); $lease.Gate.Dispose() }
