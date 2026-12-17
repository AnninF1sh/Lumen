using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace Lumen.App.Services;

/// <summary>
/// Registers a per-user logon scheduled task that starts Lumen with highest
/// privileges. A scheduled task avoids the UAC prompt of a plain Run-key
/// startup entry while still starting after the user signs in.
/// </summary>
public static class AutoStartService
{
    private const string TaskName = "Lumen Screen Filter";

    public static bool IsEnabled() => RunSchtasks(new[] { "/Query", "/TN", TaskName }, out _) == 0;

    public static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            CreateOrUpdateTask();
            return;
        }
        if (!IsEnabled()) return;
        var exit = RunSchtasks(new[] { "/Delete", "/TN", TaskName, "/F" }, out var output);
        if (exit != 0)
        {
            throw new InvalidOperationException("无法删除开机启动任务。\n" + output);
        }
    }

    private static void CreateOrUpdateTask()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
        {
            throw new InvalidOperationException("无法确定 Lumen 可执行文件的位置。");
        }
        var workingDirectory = Path.GetDirectoryName(exe) ?? "";
        var user = WindowsIdentity.GetCurrent().Name;
        var xml = BuildTaskXml(exe, workingDirectory, user);
        var tempPath = Path.Combine(Path.GetTempPath(), "lumen-autostart-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllText(tempPath, xml, Encoding.Unicode);
            var exit = RunSchtasks(new[]
            {
                "/Create", "/TN", TaskName, "/XML", tempPath, "/F",
            }, out var output);
            if (exit != 0)
            {
                throw new InvalidOperationException("无法创建开机启动任务。\n" + output);
            }
        }
        finally
        {
            try
            {
                File.Delete(tempPath);
            }
            catch
            {
                // Temporary file cleanup is best-effort.
            }
        }
    }

    private static string BuildTaskXml(string executable, string workingDirectory, string user)
    {
        static string E(string value) => SecurityElement.Escape(value) ?? "";
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Lumen screen color filter auto start</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{E(user)}</UserId>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{E(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{E(executable)}</Command>
                  <WorkingDirectory>{E(workingDirectory)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;
    }

    private static int RunSchtasks(string[] arguments, out string output)
    {
        var info = new ProcessStartInfo
        {
            FileName = "schtasks.exe",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ??
                            throw new InvalidOperationException("无法启动任务计划程序 (schtasks.exe)。");
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        if (!process.WaitForExit(30000))
        {
            try
            {
                process.Kill(true);
            }
            catch
            {
                // Ignore termination failures.
            }
            throw new TimeoutException("任务计划程序操作超时。");
        }
        output = (stdout + Environment.NewLine + stderr).Trim();
        return process.ExitCode;
    }
}
