using GitCodeSearch.Model;
using GitCodeSearch.Utilities;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GitCodeSearch.Git.Implementations;

/// <summary>
/// A git process in a job object of its own, so killing it kills the processes it started too.
/// "git" is usually Git for Windows' cmd\git.exe, which runs the real git.exe as its child, and git may run a shell, a remote helper etc.
/// Process.Kill(entireProcessTree) would look through all processes of the system instead, which throws and catches an exception
/// for every process it may not open: hundreds per kill, each of which stops the application for a moment under a debugger.
/// </summary>
internal sealed class RunningGit
{
    private readonly NativeMethods.SafeJobHandle? _job;

    private RunningGit(Process process, NativeMethods.SafeJobHandle? job)
    {
        Process = process;
        _job = job;
    }

    public Process Process { get; }

    public static RunningGit Start(Repository repository, IEnumerable<string> arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        // by default git writes a path with non-ASCII characters quoted and octal-escaped ("za\305\274..."), which no file has
        var psi = new ProcessStartInfo("git", ["-c", "core.quotePath=false", .. arguments])
        {
            WorkingDirectory = repository.Path,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        if (environment != null)
        {
            foreach (var (name, value) in environment)
                psi.Environment[name] = value;
        }

        var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start git.");

        // the processes git starts from now on belong to the job too
        return new RunningGit(process, CreateJob(process));
    }

    public CancellationTokenRegistration KillOnCancel(CancellationToken cancellationToken) =>
        cancellationToken.Register(Kill);

    /// <summary>
    /// Disposes a finished git; one still running (cancelled, or its output abandoned) is killed first.
    /// The reads of its output are not waited for, they end when the last process holding the output ends.
    /// A finished git keeps the processes it left running, e.g. a background daemon.
    /// </summary>
    public void Release(params Task[] reads)
    {
        foreach (var read in reads)
            Observe(read);

        if (!HasExited())
            Kill();

        _job?.Dispose();
        Process.Dispose();
    }

    /// <summary>
    /// Ends git and the processes it started, e.g. the remote helper of a fetch.
    /// </summary>
    private void Kill()
    {
        try
        {
            if (_job != null && !_job.IsClosed && NativeMethods.TerminateJobObject(_job, 1))
                return;

            if (!Process.HasExited)
                Process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException or System.ComponentModel.Win32Exception)
        {
            Debug.WriteLine($"Failed to kill git process: {ex.Message}");
        }
    }

    private bool HasExited()
    {
        try
        {
            return Process.HasExited;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// Returns null if the process cannot be put into a job; it is then killed alone.
    /// </summary>
    private static NativeMethods.SafeJobHandle? CreateJob(Process process)
    {
        var job = NativeMethods.CreateJobObject(nint.Zero, null);

        if (job.IsInvalid)
        {
            job.Dispose();
            return null;
        }

        if (!NativeMethods.AssignProcessToJobObject(job, process.SafeHandle))
        {
            int errorCode = Marshal.GetLastPInvokeError();
            AppLog.For<GitProcess>().GitJobFailed(errorCode);
            job.Dispose();
            return null;
        }

        return job;
    }

    private static void Observe(Task task)
    {
        task.ContinueWith(t => Debug.WriteLine($"Reading the output of git failed: {t.Exception?.InnerException?.Message}"),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }
}
