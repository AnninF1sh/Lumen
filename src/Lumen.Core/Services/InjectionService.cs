using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Lumen.Core.Interop;

namespace Lumen.Core.Services;

/// <summary>
/// Installs and removes the Lumen filter DLL inside the desktop compositor
/// (dwm.exe) of the current session. This is the same general mechanism used by
/// DisplayCAL-style DWM LUT loaders: the compositor itself applies the LUT to
/// each output, so no screen capture or game overlay is involved.
/// </summary>
public sealed class InjectionService
{
    public const string HookModuleName = "lumen_filter.dll";
    private const string InitializeExport = "LumenInitialize";
    private const string ShutdownExport = "LumenShutdown";

    private readonly string _stagingDirectory;
    private readonly string _stagedDllPath;

    public InjectionService(string? stagingDirectory = null)
    {
        _stagingDirectory = stagingDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "LumenFilter");
        _stagedDllPath = Path.Combine(_stagingDirectory, HookModuleName);
    }

    public string StagingDirectory => _stagingDirectory;
    public string StagedDllPath => _stagedDllPath;

    public static string SourceDllPath =>
        Path.Combine(AppContext.BaseDirectory, HookModuleName);

    public bool IsHookLoaded()
    {
        foreach (var dwm in GetSessionDwmProcesses())
        {
            using (dwm)
            {
                try
                {
                    foreach (ProcessModule module in dwm.Modules)
                    {
                        using (module)
                        {
                            if (string.Equals(module.ModuleName, HookModuleName, StringComparison.OrdinalIgnoreCase))
                            {
                                return true;
                            }
                        }
                    }
                }
                catch
                {
                    // If modules cannot be enumerated, callers should treat the
                    // state as unknown rather than "loaded".
                }
            }
        }
        return false;
    }

    public void Inject(string? sourceDllPath = null, Action<string>? log = null)
    {
        sourceDllPath ??= SourceDllPath;
        if (!File.Exists(sourceDllPath))
        {
            throw new FileNotFoundException("找不到滤镜内核 DLL。", sourceDllPath);
        }

        EnableDebugPrivilege();

        // Remove any previous instance first. This also makes replacing the DLL
        // and changing LUT size/format safe across updates.
        Uninject(log);

        Directory.CreateDirectory(_stagingDirectory);
        ProtectDirectory(_stagingDirectory);
        File.Copy(sourceDllPath, _stagedDllPath, overwrite: true);
        ProtectFile(_stagedDllPath);

        var dwmProcesses = GetSessionDwmProcesses().ToList();
        if (dwmProcesses.Count == 0)
        {
            throw new InvalidOperationException("当前会话中找不到桌面窗口管理器 (dwm.exe)。");
        }

        var failures = new List<string>();
        foreach (var dwm in dwmProcesses)
        {
            try
            {
                log?.Invoke($"正在连接 DWM (PID {dwm.Id})…");
                var moduleBase = InjectLibrary(dwm, _stagedDllPath);
                if (moduleBase == IntPtr.Zero)
                {
                    throw new InvalidOperationException("无法把滤镜内核载入 DWM。");
                }
                if (!CallRemoteExport(dwm, moduleBase, InitializeExport, 30000))
                {
                    throw new InvalidOperationException("滤镜内核初始化失败（可能此 Windows 版本暂不受支持）。");
                }
                log?.Invoke("滤镜内核已载入。");
            }
            catch (Exception ex)
            {
                failures.Add($"DWM PID {dwm.Id}: {ex.Message}");
            }
            finally
            {
                dwm.Dispose();
            }
        }

        if (failures.Count > 0)
        {
            try { Uninject(); } catch { /* best effort rollback */ }
            throw new InvalidOperationException("滤镜内核载入失败。\n" + string.Join("\n", failures));
        }
    }

    /// <summary>Stops the filter and unloads the DLL from every DWM process in this session.</summary>
    public void Uninject(Action<string>? log = null)
    {
        EnableDebugPrivilege();

        foreach (var dwm in GetSessionDwmProcesses())
        {
            try
            {
                var moduleBase = GetRemoteModuleBaseOnce(dwm, HookModuleName);
                if (moduleBase == IntPtr.Zero)
                {
                    continue;
                }

                log?.Invoke($"正在从 DWM (PID {dwm.Id}) 卸载滤镜…");
                if (!CallRemoteExport(dwm, moduleBase, ShutdownExport, 5000))
                {
                    log?.Invoke("卸载通知未成功，改为直接释放模块。");
                }
                FreeRemote(dwm, moduleBase);

                for (var i = 0; i < 30; i++)
                {
                    if (dwm.HasExited || GetRemoteModuleBaseOnce(dwm, HookModuleName) == IntPtr.Zero)
                    {
                        break;
                    }
                    Thread.Sleep(50);
                }
            }
            catch (Exception ex)
            {
                log?.Invoke($"卸载 DWM PID {dwm.Id} 时出现问题：{ex.Message}");
            }
            finally
            {
                dwm.Dispose();
            }
        }

        try
        {
            if (File.Exists(_stagedDllPath)) File.Delete(_stagedDllPath);
        }
        catch
        {
            // Not fatal: the next Inject overwrites it.
        }
    }

    private static void EnableDebugPrivilege()
    {
        try
        {
            Process.EnterDebugMode();
        }
        catch
        {
            // Without SeDebugPrivilege opening DWM will fail with a clearer error.
        }
    }

    private static IEnumerable<Process> GetSessionDwmProcesses()
    {
        var session = Process.GetCurrentProcess().SessionId;
        foreach (var process in Process.GetProcessesByName("dwm"))
        {
            if (process.SessionId == session)
            {
                yield return process;
            }
            else
            {
                process.Dispose();
            }
        }
    }

    private static void ProtectDirectory(string path)
    {
        var session = Process.GetCurrentProcess().SessionId;
        var sddl = $"D:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;GRGX;;;WD)(A;OICI;GRGX;;;S-1-5-90-{session})";
        ApplySddl(path, sddl);
    }

    private static void ProtectFile(string path)
    {
        var session = Process.GetCurrentProcess().SessionId;
        var sddl = $"D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;WD)(A;;GRGX;;;S-1-5-90-{session})";
        ApplySddl(path, sddl);
    }

    private static void ApplySddl(string path, string sddl)
    {
        if (!NativeMethods.ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, 1, out var sd, out _))
        {
            throw new InvalidOperationException(
                $"无法创建文件权限描述符 (Win32 {Marshal.GetLastWin32Error()})。");
        }
        try
        {
            if (!NativeMethods.SetFileSecurityW(path, NativeMethods.DaclSecurityInformation, sd))
            {
                throw new InvalidOperationException(
                    $"无法设置 {path} 的访问权限 (Win32 {Marshal.GetLastWin32Error()})。");
            }
        }
        finally
        {
            NativeMethods.LocalFree(sd);
        }
    }

    private static IntPtr InjectLibrary(Process dwm, string dllPath)
    {
        var pathBytes = Encoding.ASCII.GetBytes(dllPath + "\0");
        var remoteBuffer = NativeMethods.VirtualAllocEx(dwm.Handle, IntPtr.Zero, (UIntPtr)pathBytes.Length,
            NativeMethods.MemCommit | NativeMethods.MemReserve, NativeMethods.PageReadWrite);
        if (remoteBuffer == IntPtr.Zero)
        {
            throw new InvalidOperationException(
                $"VirtualAllocEx 失败 (Win32 {Marshal.GetLastWin32Error()})。");
        }

        try
        {
            if (!NativeMethods.WriteProcessMemory(dwm.Handle, remoteBuffer, pathBytes, (UIntPtr)pathBytes.Length,
                    out _))
            {
                throw new InvalidOperationException(
                    $"WriteProcessMemory 失败 (Win32 {Marshal.GetLastWin32Error()})。");
            }

            var kernel32 = NativeMethods.GetModuleHandle("kernel32.dll");
            var loadLibrary = NativeMethods.GetProcAddress(kernel32, "LoadLibraryA");
            if (loadLibrary == IntPtr.Zero)
            {
                throw new InvalidOperationException("找不到 LoadLibraryA。");
            }

            var thread = NativeMethods.CreateRemoteThread(dwm.Handle, IntPtr.Zero, 0, loadLibrary, remoteBuffer, 0,
                out _);
            if (thread == IntPtr.Zero)
            {
                throw new InvalidOperationException(
                    $"CreateRemoteThread 失败 (Win32 {Marshal.GetLastWin32Error()})。");
            }

            try
            {
                var wait = NativeMethods.WaitForSingleObject(thread, 30000);
                NativeMethods.GetExitCodeThread(thread, out var exitCode);
                if (wait != NativeMethods.WaitObject0 || exitCode == 0)
                {
                    throw new InvalidOperationException(
                        $"LoadLibrary 在 DWM 中失败 (wait={wait}, exit={exitCode}, win32={Marshal.GetLastWin32Error()})。");
                }
            }
            finally
            {
                NativeMethods.CloseHandle(thread);
            }

            return GetRemoteModuleBase(dwm, HookModuleName);
        }
        finally
        {
            NativeMethods.VirtualFreeEx(dwm.Handle, remoteBuffer, UIntPtr.Zero, NativeMethods.MemRelease);
        }
    }

    private static bool CallRemoteExport(Process process, IntPtr moduleBase, string exportName, uint timeoutMs)
    {
        IntPtr address;
        try
        {
            address = GetRemoteExport(process, moduleBase, exportName);
        }
        catch
        {
            return false;
        }
        if (address == IntPtr.Zero)
        {
            return false;
        }

        var thread = NativeMethods.CreateRemoteThread(process.Handle, IntPtr.Zero, 0, address, IntPtr.Zero, 0, out _);
        if (thread == IntPtr.Zero)
        {
            return false;
        }

        try
        {
            var wait = NativeMethods.WaitForSingleObject(thread, timeoutMs);
            NativeMethods.GetExitCodeThread(thread, out var result);
            return wait == NativeMethods.WaitObject0 && result == 0;
        }
        finally
        {
            NativeMethods.CloseHandle(thread);
        }
    }

    private static void FreeRemote(Process process, IntPtr moduleBase)
    {
        var freeLibrary = NativeMethods.GetProcAddress(NativeMethods.GetModuleHandle("kernel32.dll"), "FreeLibrary");
        if (freeLibrary == IntPtr.Zero)
        {
            return;
        }
        var thread = NativeMethods.CreateRemoteThread(process.Handle, IntPtr.Zero, 0, freeLibrary, moduleBase, 0, out _);
        if (thread == IntPtr.Zero)
        {
            return;
        }
        try
        {
            NativeMethods.WaitForSingleObject(thread, 5000);
        }
        finally
        {
            NativeMethods.CloseHandle(thread);
        }
    }

    private static IntPtr GetRemoteModuleBaseOnce(Process process, string moduleName)
    {
        try
        {
            foreach (ProcessModule module in process.Modules)
            {
                try
                {
                    if (string.Equals(module.ModuleName, moduleName, StringComparison.OrdinalIgnoreCase))
                    {
                        return module.BaseAddress;
                    }
                }
                finally
                {
                    module.Dispose();
                }
            }
        }
        catch
        {
            // Caller retries or treats as absent.
        }
        return IntPtr.Zero;
    }

    private static IntPtr GetRemoteModuleBase(Process process, string moduleName)
    {
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var moduleBase = GetRemoteModuleBaseOnce(process, moduleName);
            if (moduleBase != IntPtr.Zero)
            {
                return moduleBase;
            }
            Thread.Sleep(50);
        }
        return IntPtr.Zero;
    }

    /// <summary>Reads the export table of the module actually mapped inside DWM.</summary>
    private static IntPtr GetRemoteExport(Process process, IntPtr moduleBase, string exportName)
    {
        var dos = new byte[0x40];
        if (!NativeMethods.ReadProcessMemory(process.Handle, moduleBase, dos, (UIntPtr)dos.Length, out _))
            return IntPtr.Zero;
        if (dos[0] != (byte)'M' || dos[1] != (byte)'Z') return IntPtr.Zero;

        var ntOffset = moduleBase + BitConverter.ToInt32(dos, 0x3C);
        var nt = new byte[0x40];
        if (!NativeMethods.ReadProcessMemory(process.Handle, ntOffset, nt, (UIntPtr)nt.Length, out _))
            return IntPtr.Zero;
        if (nt[0] != (byte)'P' || nt[1] != (byte)'E') return IntPtr.Zero;

        var magic = BitConverter.ToUInt16(nt, 0x18);
        var dataDirectory = magic == 0x20B ? 0x70 : 0x60;
        var exportDirectoryEntry = new byte[8];
        if (!NativeMethods.ReadProcessMemory(process.Handle, ntOffset + 0x18 + dataDirectory, exportDirectoryEntry,
                (UIntPtr)exportDirectoryEntry.Length, out _))
            return IntPtr.Zero;

        var exportRva = BitConverter.ToUInt32(exportDirectoryEntry, 0);
        var exportSize = BitConverter.ToUInt32(exportDirectoryEntry, 4);
        if (exportRva == 0 || exportSize == 0) return IntPtr.Zero;

        var exportDirectory = new byte[40];
        if (!NativeMethods.ReadProcessMemory(process.Handle, moduleBase + (int)exportRva, exportDirectory,
                (UIntPtr)exportDirectory.Length, out _))
            return IntPtr.Zero;

        var numberOfNames = BitConverter.ToUInt32(exportDirectory, 24);
        var addressOfFunctions = BitConverter.ToUInt32(exportDirectory, 28);
        var addressOfNames = BitConverter.ToUInt32(exportDirectory, 32);
        var addressOfNameOrdinals = BitConverter.ToUInt32(exportDirectory, 36);

        for (uint i = 0; i < numberOfNames; i++)
        {
            var nameRvaBytes = new byte[4];
            if (!NativeMethods.ReadProcessMemory(process.Handle,
                    moduleBase + (int)addressOfNames + (int)i * 4, nameRvaBytes, (UIntPtr)4, out _))
                return IntPtr.Zero;

            var nameRva = BitConverter.ToUInt32(nameRvaBytes, 0);
            var nameAddress = moduleBase + (int)nameRva;
            var untilPageEnd = 4096 - (int)(nameAddress.ToInt64() & 0xFFF);
            var nameBytes = new byte[Math.Min(64, untilPageEnd)];
            if (!NativeMethods.ReadProcessMemory(process.Handle, nameAddress, nameBytes, (UIntPtr)nameBytes.Length,
                    out _))
                continue;

            var nameLength = Array.IndexOf(nameBytes, (byte)0);
            if (nameLength < 0) continue;
            var name = Encoding.ASCII.GetString(nameBytes, 0, nameLength);
            if (!string.Equals(name, exportName, StringComparison.Ordinal)) continue;

            var ordinalBytes = new byte[2];
            if (!NativeMethods.ReadProcessMemory(process.Handle,
                    moduleBase + (int)addressOfNameOrdinals + (int)i * 2, ordinalBytes, (UIntPtr)2, out _))
                return IntPtr.Zero;

            var functionBytes = new byte[4];
            var functionEntry = moduleBase + (int)addressOfFunctions +
                                BitConverter.ToUInt16(ordinalBytes, 0) * 4;
            if (!NativeMethods.ReadProcessMemory(process.Handle, functionEntry, functionBytes, (UIntPtr)4, out _))
                return IntPtr.Zero;

            var functionRva = BitConverter.ToUInt32(functionBytes, 0);
            return functionRva == 0 ? IntPtr.Zero : moduleBase + (int)functionRva;
        }

        return IntPtr.Zero;
    }
}
