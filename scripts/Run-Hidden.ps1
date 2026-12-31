<#
.SYNOPSIS
  Runs a script of ours, and every window it opens, on a Windows desktop of its
  own: nothing shows on the screen, takes the keyboard or lands on the taskbar.

.DESCRIPTION
  Shared by every native Windows app (copy it, as a component is copied). The
  capture scripts start themselves again through it, so a screenshot run never
  interrupts whoever is using the PC. Windows still draws a window there in
  full, and PrintWindow captures it.

  What the script prints is passed on when it ends, and a failure in it is a
  failure here. Whatever it leaves running is ended with it: a window nobody
  can see could never be closed by hand.

  The real pointer and keyboard do not reach that desktop. A script that needs
  them (a hover, a click) must run on the real one.

  The script can tell where it is by $env:ONYX_HIDDEN_DESKTOP, which is '1' there.
  Keep this file pure ASCII, for Windows PowerShell 5.1.

.EXAMPLE
  & (Join-Path $PSScriptRoot 'Run-Hidden.ps1') -File $PSCommandPath -Parameters $PSBoundParameters
#>
param(
  [Parameter(Mandatory = $true)][string]$File,
  # The script's own parameters, as its $PSBoundParameters gives them.
  [Collections.IDictionary]$Parameters = @{},
  # What separates an array's items: it reaches the script as one string.
  [string]$Separator = ' ',
  [int]$TimeoutSeconds = 600
)

$ErrorActionPreference = 'Stop'

if (-not ('HiddenDesktop' -as [type])) {
  Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

public static class HiddenDesktop {
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct STARTUPINFO {
    public int cb; public string reserved, desktop, title; public int x, y, xSize, ySize, xChars, yChars, fill, flags;
    public short show, cbReserved2; public IntPtr reserved2, stdIn, stdOut, stdErr;
  }
  [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION { public IntPtr process, thread; public int pid, tid; }
  [StructLayout(LayoutKind.Sequential)] struct JOB_LIMITS {
    public long processTime, jobTime; public uint flags; public UIntPtr minSet, maxSet; public uint active; public UIntPtr affinity;
    public uint priority, scheduling; public ulong io1, io2, io3, io4, io5, io6; public UIntPtr processMemory, jobMemory, peakProcess, peakJob;
  }

  [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateDesktopW(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
  [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateProcessW(string app, StringBuilder command, IntPtr processSecurity, IntPtr threadSecurity, bool inherit, uint flags, IntPtr environment, string folder, ref STARTUPINFO startup, out PROCESS_INFORMATION info);
  [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateJobObjectW(IntPtr security, string name);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetInformationJobObject(IntPtr job, int kind, ref JOB_LIMITS limits, int size);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
  [DllImport("kernel32.dll")] static extern bool TerminateJobObject(IntPtr job, uint code);
  [DllImport("kernel32.dll")] static extern bool TerminateProcess(IntPtr process, uint code);
  [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
  [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
  [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr process, out int code);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

  static int runs;

  /// <summary>Runs a command line there and waits. The exit code is -1 when it ran out of time.</summary>
  public static int Run(string command, int seconds, out string output) {
    string name = "OnyxHidden-" + Process.GetCurrentProcess().Id + "-" + Interlocked.Increment(ref runs);
    IntPtr desktop = CreateDesktopW(name, IntPtr.Zero, IntPtr.Zero, 0, 0x10000000, IntPtr.Zero); // GENERIC_ALL
    if (desktop == IntPtr.Zero) throw new Win32Exception();
    IntPtr job = IntPtr.Zero;
    try {
      // The job ends everything started here, also when this process is itself ended.
      job = CreateJobObjectW(IntPtr.Zero, null);
      if (job == IntPtr.Zero) throw new Win32Exception();
      var limits = new JOB_LIMITS { flags = 0x2000 }; // KILL_ON_JOB_CLOSE
      if (!SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf(typeof(JOB_LIMITS)))) throw new Win32Exception();

      using (var pipe = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable)) {
        IntPtr write = pipe.ClientSafePipeHandle.DangerousGetHandle();
        var startup = new STARTUPINFO { desktop = "WinSta0\\" + name, flags = 0x100, stdOut = write, stdErr = write }; // USESTDHANDLES
        startup.cb = Marshal.SizeOf(typeof(STARTUPINFO));
        PROCESS_INFORMATION info;
        // SUSPENDED until it is in the job; NO_WINDOW for its console.
        if (!CreateProcessW(null, new StringBuilder(command), IntPtr.Zero, IntPtr.Zero, true, 0x08000004, IntPtr.Zero, null, ref startup, out info)) throw new Win32Exception();
        pipe.DisposeLocalCopyOfClientHandle();
        try {
          if (!AssignProcessToJobObject(job, info.process)) { var error = new Win32Exception(); TerminateProcess(info.process, 1); throw error; }
          string text = "";
          var reader = new Thread(() => { using (var r = new StreamReader(pipe, Console.OutputEncoding)) text = r.ReadToEnd(); });
          reader.Start();
          ResumeThread(info.thread);
          bool ended = WaitForSingleObject(info.process, (uint)seconds * 1000) == 0;
          int code = -1;
          if (ended) GetExitCodeProcess(info.process, out code);
          // First, or an app left open would hold the pipe and the reader would wait for it.
          TerminateJobObject(job, 1);
          reader.Join();
          output = text;
          return code;
        } finally { CloseHandle(info.thread); CloseHandle(info.process); }
      }
    } finally {
      if (job != IntPtr.Zero) CloseHandle(job);
      CloseDesktop(desktop);
    }
  }
}
'@
}

function Format-Argument([string]$text) {
  # A backslash before a quote, or before the closing one, is doubled.
  '"' + (($text -replace '(\\*)"', '$1$1\"') -replace '(\\+)$', '$1$1') + '"'
}

$command = 'powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File ' + (Format-Argument ([IO.Path]::GetFullPath($File)))
foreach ($name in $Parameters.Keys) {
  $value = $Parameters[$name]
  if ($value -is [Management.Automation.SwitchParameter]) { if ($value) { $command += " -$name" } }
  else { $command += " -$name " + (Format-Argument (@($value) -join $Separator)) }
}

$printed = ''
$before = $env:ONYX_HIDDEN_DESKTOP
$env:ONYX_HIDDEN_DESKTOP = '1'
try { $code = [HiddenDesktop]::Run($command, $TimeoutSeconds, [ref]$printed) }
finally { $env:ONYX_HIDDEN_DESKTOP = $before }

if ($printed.Trim()) { Write-Output $printed.TrimEnd() }
$script = Split-Path $File -Leaf
if ($code -eq -1) { throw "$script was still running after $TimeoutSeconds seconds, and was ended." }
if ($code -ne 0) { throw "$script failed with exit code $code." }
