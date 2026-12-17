using System.Collections.ObjectModel;
using XamppControl.Core;
using XamppControl.Databases;
using XamppControl.Doctor;
using XamppControl.Modules;
using XamppControl.Php;
using XamppControl.Sites;
using XamppControl.Updates;

namespace XamppControl.ViewModels;

/// <summary>One finding in the Doctor's list.</summary>
/// <param name="finding">What the check found.</param>
public sealed class DoctorRow(DoctorFinding finding)
{
    /// <summary>What the check found.</summary>
    public DoctorFinding Finding { get; } = finding;

    /// <summary>What was checked.</summary>
    public string Title => Finding.Title;

    /// <summary>What was found.</summary>
    public string Detail => Finding.Detail;

    /// <summary>True when there is nothing to do; the mark is green.</summary>
    public bool IsOk => Finding.State == DoctorState.Ok;

    /// <summary>True for a suggestion; the mark is blue.</summary>
    public bool IsAdvice => Finding.State == DoctorState.Advice;

    /// <summary>True for something worth a look; the mark is amber.</summary>
    public bool IsWarning => Finding.State == DoctorState.Warning;

    /// <summary>True for something broken; the mark is red.</summary>
    public bool IsProblem => Finding.State == DoctorState.Problem;

    /// <summary>The mark's text: a check mark, "i" for a suggestion, "!" for warnings and problems.</summary>
    public string Mark => Finding.State switch
    {
        DoctorState.Ok => "✓",
        DoctorState.Advice => "i",
        _ => "!",
    };

    /// <summary>True when the panel can do something about the finding; shows the fix button.</summary>
    public bool HasFix => Finding.Fix != DoctorFix.None;

    /// <summary>The fix button's text.</summary>
    public string FixLabel => Finding.Fix switch
    {
        DoctorFix.RepairMySql => Loc.T("Doctor.FixRepair"),
        DoctorFix.SolvePorts => Loc.T("Doctor.FixPorts"),
        DoctorFix.WriteHosts => Loc.T("Doctor.FixHosts"),
        DoctorFix.TrustAuthority => Loc.T("Doctor.FixTrust"),
        DoctorFix.DownloadRuntime => Loc.T("Doctor.FixRuntime"),
        DoctorFix.SetRootPassword => Loc.T("Doctor.FixRootPassword"),
        DoctorFix.LimitMySql => Loc.T("Doctor.FixLimitMySql"),
        DoctorFix.PhpSessions => Loc.T("Doctor.FixPhpSessions"),
        _ => "",
    };
}

/// <summary>
/// The Doctor: runs every check the panel knows and lists what it found, each with its fix where there is one.
/// </summary>
/// <param name="main">The panel the checks look at.</param>
public sealed class DoctorViewModel(MainViewModel main) : ObservableObject
{
    private string _summary = "";
    private string _status = "";
    private bool _isBusy;

    /// <summary>The findings, in the checks' order.</summary>
    public ObservableCollection<DoctorRow> Rows { get; } = [];

    /// <summary>The headline: "Everything looks fine", or how many problems and warnings there are.</summary>
    public string Summary
    {
        get => _summary;
        private set => SetField(ref _summary, value);
    }

    /// <summary>What the Doctor is doing, or what the last fix did.</summary>
    public string Status
    {
        get => _status;
        private set => SetField(ref _status, value);
    }

    /// <summary>True while the checks or a fix run; the buttons are off.</summary>
    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsIdle));
            }
        }
    }

    /// <summary>True when nothing runs.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Runs every check and lists the findings.</summary>
    /// <returns>A task that completes when the list is filled.</returns>
    public async Task CheckAsync()
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await RunChecksAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Carries out a finding's fix, then checks again.</summary>
    /// <param name="row">The finding.</param>
    /// <param name="confirm">
    /// Asks before a step that changes files: receives the title, the explanation and the button's text, and
    /// returns true to go ahead.
    /// </param>
    /// <returns>A task that completes when the fix is done and the list is current.</returns>
    public async Task FixAsync(DoctorRow row, Func<string, string, string, Task<bool>> confirm)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            string result = await RunFixAsync(row.Finding, confirm);
            await RunChecksAsync();
            Status = result;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Runs the checks, fills the list and writes the headline.</summary>
    /// <returns>A task that completes when the list is current.</returns>
    private async Task RunChecksAsync()
    {
        Status = Loc.T("Doctor.Checking");
        List<DoctorFinding> findings = await DoctorChecks.RunAsync(main);
        Rows.Clear();
        foreach (DoctorFinding finding in findings)
        {
            Rows.Add(new DoctorRow(finding));
        }

        int problems = findings.Count(finding => finding.State == DoctorState.Problem);
        int warnings = findings.Count(finding => finding.State == DoctorState.Warning);
        int suggestions = findings.Count(finding => finding.State == DoctorState.Advice);
        if (problems + warnings > 0)
        {
            Summary = Loc.T(
                "Doctor.Found",
                Loc.Plural("Doctor.Problems", problems),
                Loc.Plural("Doctor.Warnings", warnings));
        }
        else
        {
            Summary = suggestions == 0
                ? Loc.T("Doctor.AllFine")
                : Loc.Plural("Doctor.FineWithSuggestions", suggestions);
        }
        Status = "";
    }

    /// <summary>Carries out one fix.</summary>
    /// <param name="finding">The finding it belongs to.</param>
    /// <param name="confirm">Asks before a step that changes files.</param>
    /// <returns>What the fix did, for the status line.</returns>
    private async Task<string> RunFixAsync(DoctorFinding finding, Func<string, string, string, Task<bool>> confirm)
    {
        switch (finding.Fix)
        {
            case DoctorFix.RepairMySql:
                return await RepairMySqlAsync(confirm);

            case DoctorFix.SolvePorts:
                // Starting the module brings up the port question, with "free the port" and "move the module".
                if (main.FindModule(finding.Subject) is { } module)
                {
                    await module.StartIfStoppedAsync();
                }
                return "";

            case DoctorFix.WriteHosts:
                {
                    int exitCode = await HostsFile.UpdateAsync(main.Settings.Sites.Select(site => site.Host).ToList());
                    return exitCode == 0 ? Loc.T("Doctor.HostsWritten") : Loc.T("Doctor.HostsNotWritten");
                }

            case DoctorFix.TrustAuthority:
                await SiteSetup.TrustAuthorityAsync(main);
                return "";

            case DoctorFix.SetRootPassword:
                {
                    bool isConfirmed = await confirm(
                        Loc.T("Security.RootTitle"),
                        Loc.T("Security.RootQuestion"),
                        Loc.T("Security.RootButton"));
                    return isConfirmed ? await SecurityFixes.SetRootPasswordAsync(main) : "";
                }

            case DoctorFix.LimitMySql:
                return await SecurityFixes.LimitMySqlToThisPcAsync(main);

            case DoctorFix.PhpSessions:
                {
                    // Every build that has it on, then the running web server reads php.ini again.
                    await Task.Run(() =>
                    {
                        foreach (InstalledVersion php in DoctorChecks.PhpWithBlockedSessions(main.Root))
                        {
                            PhpSessionGuard.TurnOff(php.Path);
                        }
                    });
                    foreach (string server in new[] { "Apache", NginxDriver.Name })
                    {
                        if (main.FindModule(server) is { IsRunning: true } webServer)
                        {
                            await webServer.RestartForConfigChangeAsync();
                        }
                    }
                    return Loc.T("Doctor.PhpSessionsFixed");
                }

            case DoctorFix.DownloadRuntime:
                Shell.OpenUrl(DoctorChecks.RuntimeDownloadUrl, main.Settings.Browser);
                return Loc.T("Doctor.RuntimeDownloading");

            default:
                return "";
        }
    }

    /// <summary>
    /// Repairs MySQL in two steps, each after a question: first the gentle one that keeps everything, and only
    /// when MySQL still doesn't start the one that restores the system tables.
    /// </summary>
    /// <param name="confirm">Asks before each step.</param>
    /// <returns>What the repair did.</returns>
    private async Task<string> RepairMySqlAsync(Func<string, string, string, Task<bool>> confirm)
    {
        void Report(string line) => Status = line;

        if (!await confirm(Loc.T("Repair.Title"), Loc.T("Repair.LogsQuestion"), Loc.T("Repair.LogsButton")))
        {
            return "";
        }

        MySqlRepairResult first = await MySqlRepair.ResetLogsAsync(main, Report);
        if (first.Outcome != MySqlRepairOutcome.StillFailing)
        {
            return first.Message;
        }
        if (!MySqlRepair.HasBackup(main.Root))
        {
            return Loc.T("Repair.NoBackup");
        }
        if (!await confirm(Loc.T("Repair.Title"), Loc.T("Repair.TablesQuestion"), Loc.T("Repair.TablesButton")))
        {
            return first.Message;
        }

        MySqlRepairResult second = await MySqlRepair.RestoreSystemTablesAsync(main, Report);
        return second.SavedFolder is { } saved
            ? second.Message + " " + Loc.T("Repair.OldDataKept", saved)
            : second.Message;
    }
}
