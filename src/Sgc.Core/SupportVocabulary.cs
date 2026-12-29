// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 SGC Labs contributors
//
// Additional permission under GNU GPL version 3 section 7
//
// If you modify this Program, or any covered work, by linking or combining it with
// WixToolset.BootstrapperApplicationApi and mbanative.dll from the WiX Toolset (or
// modified versions of those libraries), containing parts covered by the terms of the
// Microsoft Reciprocal License (MS-RL), the licensors of this Program grant you additional
// permission to convey the resulting work. Corresponding Source for a non-source form of
// such a combination shall include the source code for the parts of those libraries used
// as well as that of the covered work.
using System.Collections.Frozen;

namespace Sgc.Core;

// The elevated helper's support log holds only members of these closed enums, so a log line cannot carry a path, name, address or port.

/// <summary>Which operation a run was (the allowlist's names, and nothing else).</summary>
public enum SupportOp
{
    /// <summary>An operation not yet named here. One that was not on the allowlist is never run.</summary>
    Other = 0,

    /// <summary>Setting up a Snowflake proxy.</summary>
    SnowflakeSetup,

    /// <summary>Removing a Snowflake proxy.</summary>
    SnowflakeRemove,

    /// <summary>Changing a Snowflake proxy's settings.</summary>
    SnowflakeSettings,

    /// <summary>Adding or updating a Snowflake proxy's country lists.</summary>
    SnowflakeGeoIp,

    /// <summary>Updating the sharing program that is already set up.</summary>
    SnowflakeUpdate,

    /// <summary>Getting sharing ready when the app is installed or updated, or putting it right from the app. New at the end.</summary>
    SnowflakeInstall,

    /// <summary>Turning on the figures a Tor relay keeps about itself. New at the end.</summary>
    EnableMetrics,

    /// <summary>Letting the app reach a Tor relay on this PC, so it can change the relay's settings while it runs.</summary>
    EnableControl,

    /// <summary>Changing a Tor relay's settings.</summary>
    ApplySettings,

    /// <summary>Making a Tor relay's folders ones only administrators and Tor can change again.</summary>
    RestoreProtection,

    /// <summary>Restarting a Tor relay, or starting one that is stopped. New at the end, with the five after it.</summary>
    RestartRelay,

    /// <summary>Letting an account restart a Tor relay, or taking that back.</summary>
    RestartPermission,

    /// <summary>Putting right how a Tor relay starts, restarts after a crash, or is let through Windows Firewall.</summary>
    RepairRelay,

    /// <summary>Letting an account read the figures a Tor relay writes, or taking that back.</summary>
    StatsAccess,

    /// <summary>Copying the public parts of a Tor relay's bridge line for an account.</summary>
    CopyBridgeLine,

    /// <summary>Replacing a Tor relay's Tor with a newer one.</summary>
    UpdateTor,

    /// <summary>Setting up a Tor bridge on this PC.</summary>
    SetUpBridge,

    /// <summary>Taking the Tor bridge the app set up off this PC.</summary>
    RemoveBridge,

    /// <summary>Stopping the Tor bridge the app set up, until the person starts it again.</summary>
    SwitchOffBridge,
}

/// <summary>Which step of an operation (the steps' own fixed sentences, by name).</summary>
public enum SupportStep
{
    /// <summary>A step this list does not know.</summary>
    Unnamed = 0,

    /// <summary>"Checking your computer".</summary>
    CheckPc,

    /// <summary>"Looking for the list of countries".</summary>
    FindLists,

    /// <summary>"Adding sharing to Windows".</summary>
    MakeService,

    /// <summary>"Adding its record of what happens".</summary>
    MakeEventSource,

    /// <summary>"Putting the proxy in its own folder".</summary>
    MakeFolder,

    /// <summary>"Limiting how fast it can send".</summary>
    MakeSpeedLimit,

    /// <summary>"Letting you start and pause it".</summary>
    GrantUser,

    /// <summary>"Starting the proxy".</summary>
    StartProxy,

    /// <summary>"Checking that this proxy is yours to remove".</summary>
    CheckRemovable,

    /// <summary>"Stopping and removing the proxy's service".</summary>
    RemoveService,

    /// <summary>"Removing its record of what happens".</summary>
    RemoveEventSource,

    /// <summary>"Removing its speed limit".</summary>
    RemoveSpeedLimit,

    /// <summary>"Removing the proxy's folder".</summary>
    RemoveFolder,

    /// <summary>"Checking that this sharing is yours".</summary>
    CheckProxy,

    /// <summary>"Waiting for the proxy to be ready".</summary>
    WaitReady,

    /// <summary>"Saving your settings".</summary>
    SaveSettings,

    /// <summary>"Setting how fast it can send".</summary>
    SetSpeedLimit,

    /// <summary>"Setting whether it starts with Windows".</summary>
    SetStartType,

    /// <summary>"Making the proxy use them".</summary>
    ApplySettings,

    /// <summary>"Looking for a newer list of countries".</summary>
    FindNewerLists,

    /// <summary>"Stopping sharing for a moment, if needed".</summary>
    StopProxy,

    /// <summary>"Saving the list of countries".</summary>
    SaveLists,

    /// <summary>"Telling the proxy to use it".</summary>
    UseLists,

    /// <summary>"Starting the proxy again, if it was running".</summary>
    RestartProxy,

    /// <summary>"Deleting the logs kept so far" (the person asked for them to go).</summary>
    DeleteLogs,

    /// <summary>"Looking at the sharing program".</summary>
    CheckProgram,

    /// <summary>"Replacing the sharing program".</summary>
    SwapProgram,

    /// <summary>"Removing the old sharing program".</summary>
    RemoveOldProgram,

    /// <summary>
    /// "Keeping it off your home network": the firewall rule that stops the sharing program sending there. New ones go last: the numbers
    /// never change.
    /// </summary>
    MakeHomeNetworkBlock,

    /// <summary>"Removing the sharing program's home network rule" (older logs say "Removing your home network protection").</summary>
    RemoveHomeNetworkBlock,

    /// <summary>
    /// "Clearing what was left from before, if needed": a folder of the app's own (proven by its marker, or empty) left by a set-up or
    /// removal cut short.
    /// </summary>
    ClearLeftovers,

    /// <summary>"Keeping sharing as you left it": the person's stop is carried across a swap of the sharing program.</summary>
    KeepStop,

    /// <summary>"Setting who may start and stop it".</summary>
    SetWhoMayStart,

    /// <summary>"Leaving it stopped until you start it".</summary>
    LeaveStopped,

    /// <summary>"Getting it ready to start".</summary>
    MakeReady,

    /// <summary>"Clearing the sharing left in Windows": a service of the app's own whose folder is gone.</summary>
    ClearLeftService,

    /// <summary>"Repairing the settings": damaged settings written again with all that could be read.</summary>
    RepairSettings,

    /// <summary>"Resetting the settings": a data limit may have been lost, so sharing waits for the person.</summary>
    ResetSettings,

    /// <summary>"Switching sharing on".</summary>
    SwitchOn,

    /// <summary>"Finding the relay": the Tor relay on this PC. New at the end, with the nine after it.</summary>
    FindRelay,

    /// <summary>"Saving a copy of the relay's settings, if needed".</summary>
    CopyRelaySettings,

    /// <summary>"Stopping the relay, if needed".</summary>
    StopRelay,

    /// <summary>"Turning on the relay's figures, if needed".</summary>
    TurnOnRelayFigures,

    /// <summary>"Starting the relay, if needed".</summary>
    StartRelay,

    /// <summary>"Opening the relay to {app} on this PC, if needed".</summary>
    OpenRelayToApp,

    /// <summary>"Changing the relay's settings".</summary>
    ChangeRelaySettings,

    /// <summary>"Saving the permissions of its folders, if needed": the relay's folders.</summary>
    SaveRelayPermissions,

    /// <summary>"Restoring the protection of its folders, if needed": the relay's folders.</summary>
    RestoreRelayProtection,

    /// <summary>"Finishing the protection of its folders": the relay's folders.</summary>
    FinishRelayProtection,

    /// <summary>"Starting the relay". New at the end, with the ten after it.</summary>
    StartRelayAnyway,

    /// <summary>"Letting your account restart the relay".</summary>
    AllowRestart,

    /// <summary>"Taking the restart permission back".</summary>
    TakeRestartBack,

    /// <summary>"Setting the relay to start with Windows".</summary>
    StartWithWindows,

    /// <summary>"Setting the relay to restart if it crashes".</summary>
    RestartAfterCrash,

    /// <summary>"Letting the relay through Windows Firewall".</summary>
    LetRelayThroughFirewall,

    /// <summary>"Letting your account read the relay's figures".</summary>
    AllowFigures,

    /// <summary>"Stopping your account reading the relay's figures".</summary>
    TakeFiguresBack,

    /// <summary>"Copying the bridge line for your account".</summary>
    CopyBridgeLineParts,

    /// <summary>"Checking the new Tor".</summary>
    CheckNewTor,

    /// <summary>"Putting the new Tor in place".</summary>
    PlaceNewTor,

    /// <summary>"Checking this PC".</summary>
    CheckPcForBridge,

    /// <summary>"Checking the download".</summary>
    CheckTorDownload,

    /// <summary>"Clearing what an unfinished setup left, if needed".</summary>
    ClearUnfinishedBridge,

    /// <summary>"Putting Tor in its own folder".</summary>
    PlaceTor,

    /// <summary>"Letting the bridge through Windows Firewall".</summary>
    LetBridgeThroughFirewall,

    /// <summary>"Adding the bridge to Windows".</summary>
    AddBridge,

    /// <summary>"Starting the bridge".</summary>
    StartBridge,

    /// <summary>"Finding the bridge".</summary>
    FindBridge,

    /// <summary>"Stopping the bridge".</summary>
    StopBridge,

    /// <summary>"Taking the bridge out of Windows".</summary>
    RemoveBridge,

    /// <summary>"Taking its rules out of Windows Firewall".</summary>
    RemoveBridgeRules,

    /// <summary>"Deleting the bridge and its keys".</summary>
    DeleteBridge,
}

/// <summary>
/// What kind of failure a step had: the kind of exception, never its message (which can hold a path, a name or an address).
/// </summary>
public enum SupportError
{
    /// <summary>No failure.</summary>
    None = 0,

    /// <summary>Stopped on purpose (the app closed the pipe, or the helper was told to stop).</summary>
    Cancelled,

    /// <summary>Something took too long.</summary>
    TimedOut,

    /// <summary>Windows refused access.</summary>
    AccessDenied,

    /// <summary>Something that should have been there was not.</summary>
    NotFound,

    /// <summary>Reading or writing a file, folder or pipe failed.</summary>
    InputOutput,

    /// <summary>A folder or file was not one that may be acted on (others can change it, or it is a link).</summary>
    Unsafe,

    /// <summary>A value was out of range or not understood.</summary>
    BadValue,

    /// <summary>The PC was not in a state the step could work from.</summary>
    WrongState,

    /// <summary>Anything else.</summary>
    Other,

    /// <summary>What listens on a port of this PC is not the program it should be.</summary>
    NotItsPort,

    /// <summary>Windows did not show which program took a connection on this PC.</summary>
    ConnectionNotShown,

    /// <summary>The file to sign in with could not be used.</summary>
    NoSignInFile,

    /// <summary>The program that was asked did not let the helper sign in.</summary>
    NotSignedIn,

    /// <summary>The program that was asked said no.</summary>
    SaidNo,
}

/// <summary>How a run ended (the sentence the helper gave the app, by name).</summary>
public enum SupportOutcome
{
    /// <summary>Every step worked.</summary>
    Worked = 0,

    /// <summary>The request was not understood; nothing was changed.</summary>
    NotUnderstood,

    /// <summary>A check failed before anything was changed.</summary>
    CouldNotGoAhead,

    /// <summary>A step failed and every change was put back.</summary>
    PutBack,

    /// <summary>A step failed and not every change could be put back.</summary>
    NotAllPutBack,

    /// <summary>The run was stopped and every change was put back.</summary>
    Stopped,

    /// <summary>The run was stopped and not every change could be put back.</summary>
    StoppedNotAllPutBack,

    /// <summary>A removal failed part-way and must be run again.</summary>
    CouldNotFinish,

    /// <summary>Not worked, for a reason this list does not know.</summary>
    Other,

    /// <summary>A check refused to go ahead, for a reason on the closed list (<see cref="ElevatedWhy"/>); nothing was changed.</summary>
    Refused,

    /// <summary>The run was stopped before anything was changed. New at the end.</summary>
    StoppedInChecks,

    /// <summary>
    /// The run did not finish; every change was put back but the repairs a step kept on purpose (<see cref="ElevatedStep.Kept"/>). New
    /// at the end.
    /// </summary>
    PutBackButRepairs,

    /// <summary>The run was stopped; every change was put back but the repairs a step kept. New at the end.</summary>
    StoppedButRepairs,

    /// <summary>A service's program did not close, and the changes were put back. New at the end.</summary>
    DidNotClose,
}

/// <summary>Why the helper did nothing at all (it never ran an operation).</summary>
public enum SupportRefusal
{
    /// <summary>The app was not at the other end of the pipe in time.</summary>
    NoOneListening = 0,

    /// <summary>The pipe was not made by the app's program, or not by the account the helper runs as.</summary>
    NotTheApp,

    /// <summary>No request came in time, or the pipe closed before one did.</summary>
    NoRequest,

    /// <summary>The request was not on the allowlist, was not the one started for, was not well formed, or named another account.</summary>
    RequestNotUnderstood,

    /// <summary>The account the helper runs as is not a real person's account on this PC.</summary>
    NotARealAccount,

    /// <summary>Windows' own records were not as the helper needs.</summary>
    RecordsOdd,

    /// <summary>Another helper held the one-at-a-time lock, so this one changed nothing.</summary>
    Busy,

    /// <summary>Something nobody foresaw.</summary>
    Unexpected,

    /// <summary>The helper ran as another account than the app, which may not open the app's pipe. New at the end.</summary>
    AnotherAccount,

    /// <summary>A file of the install was in use. New at the end.</summary>
    FilesInUse,
}

/// <summary>
/// The fixed sentences and names behind the enums, and the helper's free text (operation names, step sentences, exceptions) mapped onto
/// them. Anything not on the list becomes the enum's unknown member.
/// </summary>
public static class SupportVocabulary
{
    /// <summary>The name the helper knows setting up a proxy by (<c>SnowflakeSetup.OperationName</c> is this).</summary>
    public const string SetupOperationName = "snowflake-setup";

    /// <summary>The name the helper knows removing a proxy by (<c>SnowflakeRemove.OperationName</c> is this).</summary>
    public const string RemoveOperationName = "snowflake-remove";

    /// <summary>The name the helper knows changing a proxy's settings by (<c>SnowflakeSettingsChange.OperationName</c> is this).</summary>
    public const string SettingsOperationName = "snowflake-settings";

    /// <summary>
    /// The name the helper knows adding or updating a proxy's country lists by (<c>SnowflakeGeoIpUpdate.OperationName</c> is this).
    /// </summary>
    public const string GeoIpOperationName = "snowflake-geoip";

    /// <summary>The name the helper knows replacing a proxy's program by (<c>SnowflakeUpdate.OperationName</c> is this).</summary>
    public const string UpdateOperationName = "snowflake-update";

    /// <summary>
    /// The name the helper knows getting sharing ready, or putting it right, by (<c>SnowflakeInstall.OperationName</c> is this).
    /// </summary>
    public const string InstallOperationName = "snowflake-install";

    /// <summary>The name the helper knows turning on a Tor relay's figures by.</summary>
    public const string MetricsOperationName = "enable-metrics";

    /// <summary>The name the helper knows letting the app reach a Tor relay by.</summary>
    public const string ControlOperationName = "enable-control";

    /// <summary>The name the helper knows a change of a Tor relay's settings by.</summary>
    public const string ApplySettingsOperationName = "apply-settings";

    /// <summary>The name the helper knows restoring the protection of a Tor relay's folders by.</summary>
    public const string RestoreProtectionOperationName = "restore-protection";

    /// <summary>The name the helper knows restarting a Tor relay by.</summary>
    public const string RestartRelayOperationName = "restart-relay";

    /// <summary>The name the helper knows changing who may restart a Tor relay by.</summary>
    public const string RestartPermissionOperationName = "restart-permission";

    /// <summary>The name the helper knows repairing how a Tor relay is set up in Windows by.</summary>
    public const string RepairRelayOperationName = "repair-relay";

    /// <summary>The name the helper knows changing who may read a Tor relay's figures by.</summary>
    public const string StatsAccessOperationName = "stats-access";

    /// <summary>The name the helper knows copying a Tor relay's bridge line by.</summary>
    public const string CopyBridgeLineOperationName = "copy-bridge-line";

    /// <summary>The name the helper knows updating a Tor relay's Tor by.</summary>
    public const string UpdateTorOperationName = "update-tor";

    /// <summary>The name the helper knows setting up a Tor bridge by.</summary>
    public const string SetUpBridgeOperationName = "set-up-bridge";

    /// <summary>The name the helper knows removing the Tor bridge by.</summary>
    public const string RemoveBridgeOperationName = "remove-bridge";

    /// <summary>The name the helper knows stopping the Tor bridge by.</summary>
    public const string SwitchOffBridgeOperationName = "switch-off-bridge";

    /// <summary>
    /// The sentence of the step that deletes the logs kept so far (<c>SnowflakeSettingsChange.DeleteLogsStep</c> is this).
    /// </summary>
    public const string DeleteLogsStepSentence = "Deleting the logs kept so far";

    private static readonly FrozenDictionary<string, SupportOp> Ops = new Dictionary<string, SupportOp>(StringComparer.Ordinal)
    {
        [SetupOperationName] = SupportOp.SnowflakeSetup,
        [RemoveOperationName] = SupportOp.SnowflakeRemove,
        [SettingsOperationName] = SupportOp.SnowflakeSettings,
        [GeoIpOperationName] = SupportOp.SnowflakeGeoIp,
        [UpdateOperationName] = SupportOp.SnowflakeUpdate,
        [InstallOperationName] = SupportOp.SnowflakeInstall,
        [MetricsOperationName] = SupportOp.EnableMetrics,
        [ControlOperationName] = SupportOp.EnableControl,
        [ApplySettingsOperationName] = SupportOp.ApplySettings,
        [RestoreProtectionOperationName] = SupportOp.RestoreProtection,
        [RestartRelayOperationName] = SupportOp.RestartRelay,
        [RestartPermissionOperationName] = SupportOp.RestartPermission,
        [RepairRelayOperationName] = SupportOp.RepairRelay,
        [StatsAccessOperationName] = SupportOp.StatsAccess,
        [CopyBridgeLineOperationName] = SupportOp.CopyBridgeLine,
        [UpdateTorOperationName] = SupportOp.UpdateTor,
        [SetUpBridgeOperationName] = SupportOp.SetUpBridge,
        [RemoveBridgeOperationName] = SupportOp.RemoveBridge,
        [SwitchOffBridgeOperationName] = SupportOp.SwitchOffBridge,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, SupportStep> Steps = new Dictionary<string, SupportStep>(StringComparer.Ordinal)
    {
        ["Checking your computer"] = SupportStep.CheckPc,
        ["Looking for the list of countries"] = SupportStep.FindLists,
        ["Adding sharing to Windows"] = SupportStep.MakeService,
        ["Adding its record of what happens"] = SupportStep.MakeEventSource,
        ["Putting its files in their own folder"] = SupportStep.MakeFolder,
        ["Limiting how fast it can send"] = SupportStep.MakeSpeedLimit,
        ["Letting you start and pause it"] = SupportStep.GrantUser,
        ["Starting sharing"] = SupportStep.StartProxy,
        ["Checking that this is yours to remove"] = SupportStep.CheckRemovable,
        ["Stopping sharing and removing it from Windows"] = SupportStep.RemoveService,
        ["Removing its record of what happens"] = SupportStep.RemoveEventSource,
        ["Removing its speed limit"] = SupportStep.RemoveSpeedLimit,
        ["Removing its files"] = SupportStep.RemoveFolder,
        ["Checking that this sharing is yours"] = SupportStep.CheckProxy,
        ["Waiting for {app} to be ready"] = SupportStep.WaitReady,
        ["Saving your settings"] = SupportStep.SaveSettings,
        ["Setting how fast it can send"] = SupportStep.SetSpeedLimit,
        ["Setting whether it starts with Windows"] = SupportStep.SetStartType,
        ["Making {app} use them"] = SupportStep.ApplySettings,
        ["Looking for a newer list of countries"] = SupportStep.FindNewerLists,
        ["Stopping sharing for a moment, if needed"] = SupportStep.StopProxy,
        ["Saving the list of countries"] = SupportStep.SaveLists,
        ["Telling {app} to use it"] = SupportStep.UseLists,
        ["Starting sharing again, if it was running"] = SupportStep.RestartProxy,
        [DeleteLogsStepSentence] = SupportStep.DeleteLogs,
        ["Looking at the sharing program"] = SupportStep.CheckProgram,
        ["Replacing the sharing program"] = SupportStep.SwapProgram,
        ["Removing the old sharing program"] = SupportStep.RemoveOldProgram,
        ["Keeping it off your home network"] = SupportStep.MakeHomeNetworkBlock,
        ["Removing the sharing program's home network rule"] = SupportStep.RemoveHomeNetworkBlock,
        ["Clearing what was left from before, if needed"] = SupportStep.ClearLeftovers,
        ["Keeping sharing as you left it"] = SupportStep.KeepStop,
        ["Setting who may start and stop it"] = SupportStep.SetWhoMayStart,
        ["Leaving it stopped until you start it"] = SupportStep.LeaveStopped,
        ["Getting it ready to start"] = SupportStep.MakeReady,
        ["Clearing the sharing left in Windows"] = SupportStep.ClearLeftService,
        ["Repairing the settings"] = SupportStep.RepairSettings,
        ["Resetting the settings"] = SupportStep.ResetSettings,
        ["Switching sharing on"] = SupportStep.SwitchOn,
        ["Finding the relay"] = SupportStep.FindRelay,
        ["Saving a copy of the relay's settings, if needed"] = SupportStep.CopyRelaySettings,
        ["Stopping the relay, if needed"] = SupportStep.StopRelay,
        ["Turning on the relay's figures, if needed"] = SupportStep.TurnOnRelayFigures,
        ["Starting the relay, if needed"] = SupportStep.StartRelay,
        ["Opening the relay to {app} on this PC, if needed"] = SupportStep.OpenRelayToApp,
        ["Changing the relay's settings"] = SupportStep.ChangeRelaySettings,
        ["Saving the permissions of its folders, if needed"] = SupportStep.SaveRelayPermissions,
        ["Restoring the protection of its folders, if needed"] = SupportStep.RestoreRelayProtection,
        ["Finishing the protection of its folders"] = SupportStep.FinishRelayProtection,
        ["Starting the relay"] = SupportStep.StartRelayAnyway,
        ["Letting your account restart the relay"] = SupportStep.AllowRestart,
        ["Taking the restart permission back"] = SupportStep.TakeRestartBack,
        ["Setting the relay to start with Windows"] = SupportStep.StartWithWindows,
        ["Setting the relay to restart if it crashes"] = SupportStep.RestartAfterCrash,
        ["Letting the relay through Windows Firewall"] = SupportStep.LetRelayThroughFirewall,
        ["Letting your account read the relay's figures"] = SupportStep.AllowFigures,
        ["Stopping your account reading the relay's figures"] = SupportStep.TakeFiguresBack,
        ["Copying the bridge line for your account"] = SupportStep.CopyBridgeLineParts,
        ["Checking the new Tor"] = SupportStep.CheckNewTor,
        ["Putting the new Tor in place"] = SupportStep.PlaceNewTor,
        ["Checking this PC"] = SupportStep.CheckPcForBridge,
        ["Checking the download"] = SupportStep.CheckTorDownload,
        ["Clearing what an unfinished setup left, if needed"] = SupportStep.ClearUnfinishedBridge,
        ["Putting Tor in its own folder"] = SupportStep.PlaceTor,
        ["Letting the bridge through Windows Firewall"] = SupportStep.LetBridgeThroughFirewall,
        ["Adding the bridge to Windows"] = SupportStep.AddBridge,
        ["Starting the bridge"] = SupportStep.StartBridge,
        ["Finding the bridge"] = SupportStep.FindBridge,
        ["Stopping the bridge"] = SupportStep.StopBridge,
        ["Taking the bridge out of Windows"] = SupportStep.RemoveBridge,
        ["Taking its rules out of Windows Firewall"] = SupportStep.RemoveBridgeRules,
        ["Deleting the bridge and its keys"] = SupportStep.DeleteBridge,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Sentences an earlier version showed for a step, still recognised in older logs. <see cref="SentenceOf"/> answers with the current
    /// one.
    /// </summary>
    private static readonly FrozenDictionary<string, SupportStep> OlderSteps = new Dictionary<string, SupportStep>(StringComparer.Ordinal)
    {
        ["Removing your home network protection"] = SupportStep.RemoveHomeNetworkBlock,
        // Until 0.9.1 the first start of sharing was called Set up, and its steps said so
        ["Setting up sharing"] = SupportStep.MakeService,
        ["Setting up its record of what happens"] = SupportStep.MakeEventSource,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private static readonly FrozenDictionary<string, SupportOutcome> Outcomes =
        new Dictionary<string, SupportOutcome>(StringComparer.Ordinal)
        {
            [ElevatedRunner.NotUnderstood] = SupportOutcome.NotUnderstood,
            [ElevatedRunner.CouldNotGoAhead] = SupportOutcome.CouldNotGoAhead,
            [ElevatedRunner.PutBack] = SupportOutcome.PutBack,
            [ElevatedRunner.NotAllPutBack] = SupportOutcome.NotAllPutBack,
            [ElevatedRunner.Stopped] = SupportOutcome.Stopped,
            [ElevatedRunner.StoppedNotAllPutBack] = SupportOutcome.StoppedNotAllPutBack,
            [ElevatedRunner.CouldNotFinish] = SupportOutcome.CouldNotFinish,
            [ElevatedRunner.StoppedInChecks] = SupportOutcome.StoppedInChecks,
            [ElevatedRunner.PutBackButRepairs] = SupportOutcome.PutBackButRepairs,
            [ElevatedRunner.StoppedButRepairs] = SupportOutcome.StoppedButRepairs,
            [ElevatedRunner.DidNotClose] = SupportOutcome.DidNotClose,
        }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Every sentence a step may have and still be named in the log (for the tests that keep this list whole).</summary>
    internal static IReadOnlyCollection<string> KnownStepSentences => [.. Steps.Keys.Select(AppIdentity.Fill)];

    /// <summary>Every operation name that is named in the log.</summary>
    internal static IReadOnlyCollection<string> KnownOperationNames => Ops.Keys;

    /// <summary>The operation of this name, or <see cref="SupportOp.Other"/>.</summary>
    public static SupportOp OpOf(string? name) => name is not null && Ops.TryGetValue(name, out SupportOp op) ? op : SupportOp.Other;

    /// <summary>The step with exactly this sentence, or <see cref="SupportStep.Unnamed"/>.</summary>
    public static SupportStep StepOf(string? say)
    {
        if (say is null) { return SupportStep.Unnamed; }
        string neutral = AppIdentity.Neutral(say);
        if (Steps.TryGetValue(neutral, out SupportStep step)) { return step; }
        return OlderSteps.TryGetValue(neutral, out step) ? step : SupportStep.Unnamed;
    }

    /// <summary>
    /// How a result ended: <see cref="SupportOutcome.Worked"/> when done, otherwise the outcome whose sentence the reason is, or
    /// <see cref="SupportOutcome.Other"/>.
    /// </summary>
    public static SupportOutcome OutcomeOf(ElevatedResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Done) { return SupportOutcome.Worked; }
        if (WhyOf(result) != ElevatedWhy.None) { return SupportOutcome.Refused; }
        return result.Reason is not null && Outcomes.TryGetValue(result.Reason, out SupportOutcome outcome)
            ? outcome
            : SupportOutcome.Other;
    }

    /// <summary>
    /// The reason a check refused for, or <see cref="ElevatedWhy.None"/> when the run did not end in a refusal or the value is not on the
    /// list.
    /// </summary>
    public static ElevatedWhy WhyOf(ElevatedResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return !result.Done && result.Why != ElevatedWhy.None && Enum.IsDefined(result.Why) ? result.Why : ElevatedWhy.None;
    }

    /// <summary>The kind of failure an exception is, by its type or the kind a refusal names: its message and data are never looked at.</summary>
    public static SupportError ErrorOf(Exception? exception) => exception switch
    {
        null => SupportError.None,
        ElevatedRefusal { Kind: not SupportError.None } refusal => refusal.Kind,
        OperationCanceledException => SupportError.Cancelled,
        TimeoutException => SupportError.TimedOut,
        UnauthorizedAccessException => SupportError.AccessDenied,
        FileNotFoundException or DirectoryNotFoundException => SupportError.NotFound,
        UnsafePathException => SupportError.Unsafe,
        IOException => SupportError.InputOutput,
        ArgumentException or FormatException or InvalidDataException or OverflowException => SupportError.BadValue,
        InvalidOperationException or ObjectDisposedException or NotSupportedException => SupportError.WrongState,
        _ => SupportError.Other,
    };

    /// <summary>
    /// What the person reads for a step, which is the sentence the progress window showed; empty for <see cref="SupportStep.Unnamed"/>.
    /// </summary>
    public static string SentenceOf(SupportStep step)
    {
        foreach (KeyValuePair<string, SupportStep> pair in Steps)
        {
            if (pair.Value == step) { return AppIdentity.Fill(pair.Key); }
        }
        return string.Empty;
    }
}

