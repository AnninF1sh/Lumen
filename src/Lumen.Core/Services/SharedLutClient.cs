using System.Runtime.InteropServices;
using Lumen.Core.Interop;

namespace Lumen.Core.Services;

public sealed class MonitorPublishState
{
    public int Left { get; set; }
    public int Top { get; set; }
    public bool Enabled { get; set; } = true;
    public float[]? SdrLut { get; set; }
    public float[]? HdrLut { get; set; }
}

/// <summary>
/// Writer for the session-local shared memory section that the DWM filter DLL
/// polls in Present. Layout mirrors native/lumen_filter/lumen_shared.h.
/// </summary>
public sealed unsafe class SharedLutClient : IDisposable
{
    public const int MaxMonitors = 4;
    public const int LutSize = 33;
    public const int Flavors = 2;
    public const int LutSlots = MaxMonitors * Flavors;
    public const int LutFloatsPerSlot = LutSize * LutSize * LutSize * 4;
    public const long BlockBytes = (long)LutFloatsPerSlot * sizeof(float);
    public const int DataOffset = 128;
    public const long TotalBytes = DataOffset + BlockBytes * LutSlots;

    private const uint Magic = 0x454D554C; // 'LUME'
    private const uint Version = 1;
    private const uint FlagFilterEnabled = 1;
    private const uint FlagMonitorEnabled = 1;
    private const string MappingName = @"Local\LumenFilterShared";

    private readonly object _gate = new();
    private readonly uint[] _stamps = new uint[LutSlots];
    private readonly float[]?[] _slotLuts = new float[]?[LutSlots];
    private IntPtr _mapping;
    private IntPtr _view;
    private long _sequence;
    private bool _disposed;

    public bool IsConnected => _view != IntPtr.Zero;

    public bool TryConnect(TimeSpan timeout)
    {
        lock (_gate)
        {
            if (_view != IntPtr.Zero) return true;
            var deadline = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < deadline)
            {
                var mapping = NativeMethods.OpenFileMappingW(NativeMethods.FileMapAllAccess, false, MappingName);
                if (mapping != IntPtr.Zero)
                {
                    var view = NativeMethods.MapViewOfFile(mapping, NativeMethods.FileMapAllAccess, 0, 0,
                        (UIntPtr)TotalBytes);
                    if (view != IntPtr.Zero)
                    {
                        var header = (byte*)view;
                        var magic = *(uint*)(header + 8);
                        var version = *(uint*)(header + 12);
                        var lutSize = *(uint*)(header + 16);
                        if (magic == Magic && version == Version && lutSize == LutSize)
                        {
                            // Wait for a stable (even) sequence. If a previous
                            // writer crashed mid-publish, repair the seqlock after
                            // a short grace period.
                            var seq = Volatile.Read(ref *(long*)header);
                            var seqDeadline = DateTime.UtcNow + TimeSpan.FromMilliseconds(400);
                            while ((seq & 1) != 0 && DateTime.UtcNow < seqDeadline)
                            {
                                Thread.Sleep(5);
                                seq = Volatile.Read(ref *(long*)header);
                            }
                            if ((seq & 1) != 0)
                            {
                                seq++;
                                Volatile.Write(ref *(long*)header, seq);
                            }

                            _mapping = mapping;
                            _view = view;
                            _sequence = seq;
                            for (var i = 0; i < LutSlots; i++)
                            {
                                _stamps[i] = *(uint*)(header + 96 + i * 4);
                                _slotLuts[i] = null;
                            }
                            return true;
                        }
                    }

                    if (view != IntPtr.Zero) NativeMethods.UnmapViewOfFile(view);
                    NativeMethods.CloseHandle(mapping);
                }

                Thread.Sleep(25);
            }
            return false;
        }
    }

    /// <summary>
    /// Publishes monitor positions, enabled flags, the global filter flag and any
    /// changed LUT arrays. Unchanged arrays (by reference) are not rewritten.
    /// </summary>
    public bool Publish(IReadOnlyList<MonitorPublishState> monitors, bool filterEnabled, bool forceRewrite = false)
    {
        lock (_gate)
        {
            if (_disposed || _view == IntPtr.Zero) return false;

            if (monitors.Count > MaxMonitors)
            {
                throw new ArgumentException($"最多支持 {MaxMonitors} 块显示器。", nameof(monitors));
            }

            var changed = new bool[LutSlots];
            var pending = new float[]?[LutSlots];

            for (var m = 0; m < MaxMonitors; m++)
            {
                for (var flavor = 0; flavor < Flavors; flavor++)
                {
                    var slot = m * 2 + flavor;
                    float[]? lut = null;
                    if (m < monitors.Count)
                    {
                        lut = flavor == 0 ? monitors[m].SdrLut : monitors[m].HdrLut;
                    }

                    if (lut != null)
                    {
                        if (lut.Length != LutFloatsPerSlot)
                        {
                            throw new ArgumentException(
                                $"LUT 数据长度应为 {LutFloatsPerSlot} 个 float。", nameof(monitors));
                        }
                        if (forceRewrite || !ReferenceEquals(_slotLuts[slot], lut))
                        {
                            changed[slot] = true;
                            pending[slot] = lut;
                        }
                        _slotLuts[slot] = lut;
                    }
                }
            }

            var b = (byte*)_view;
            var flags = filterEnabled ? FlagFilterEnabled : 0u;

            // The UI can ask for a publish from both the interaction handler
            // and the LUT worker. Skip exact duplicates so they do not bump
            // the seqlock and schedule another full DWM refresh each time.
            var headerMatches = *(uint*)(b + 8) == Magic &&
                                *(uint*)(b + 12) == Version &&
                                *(uint*)(b + 16) == LutSize &&
                                *(uint*)(b + 20) == flags &&
                                *(uint*)(b + 24) == (uint)monitors.Count &&
                                *(uint*)(b + 28) == 0;
            for (var m = 0; m < MaxMonitors && headerMatches; m++)
            {
                var p = b + 32 + m * 16;
                if (m < monitors.Count)
                {
                    var state = monitors[m];
                    headerMatches = *(int*)(p + 0) == state.Left &&
                                    *(int*)(p + 4) == state.Top &&
                                    *(uint*)(p + 8) == (state.Enabled ? FlagMonitorEnabled : 0u) &&
                                    *(uint*)(p + 12) == 0;
                }
                else
                {
                    headerMatches = *(int*)(p + 0) == 0 && *(int*)(p + 4) == 0 &&
                                    *(uint*)(p + 8) == 0 && *(uint*)(p + 12) == 0;
                }
            }
            var anyLutChanged = false;
            for (var slot = 0; slot < LutSlots; slot++)
            {
                anyLutChanged |= changed[slot];
            }
            if (headerMatches && !anyLutChanged)
            {
                return false;
            }

            var odd = _sequence + 1;
            Volatile.Write(ref *(long*)b, odd);
            Interlocked.MemoryBarrier();

            *(uint*)(b + 8) = Magic;
            *(uint*)(b + 12) = Version;
            *(uint*)(b + 16) = LutSize;
            *(uint*)(b + 20) = flags;
            *(uint*)(b + 24) = (uint)monitors.Count;
            *(uint*)(b + 28) = 0;

            for (var m = 0; m < MaxMonitors; m++)
            {
                var p = b + 32 + m * 16;
                if (m < monitors.Count)
                {
                    var state = monitors[m];
                    *(int*)(p + 0) = state.Left;
                    *(int*)(p + 4) = state.Top;
                    *(uint*)(p + 8) = state.Enabled ? FlagMonitorEnabled : 0u;
                    *(uint*)(p + 12) = 0;
                }
                else
                {
                    *(int*)(p + 0) = 0;
                    *(int*)(p + 4) = 0;
                    *(uint*)(p + 8) = 0;
                    *(uint*)(p + 12) = 0;
                }
            }

            for (var slot = 0; slot < LutSlots; slot++)
            {
                if (changed[slot])
                {
                    _stamps[slot]++;
                    if (_stamps[slot] == 0) _stamps[slot] = 1;
                }
                *(uint*)(b + 96 + slot * 4) = _stamps[slot];
            }

            for (var slot = 0; slot < LutSlots; slot++)
            {
                if (!changed[slot] || pending[slot] is null) continue;
                fixed (float* src = pending[slot])
                {
                    var dst = b + DataOffset + slot * BlockBytes;
                    Buffer.MemoryCopy(src, dst, BlockBytes, BlockBytes);
                }
            }

            Interlocked.MemoryBarrier();
            var even = odd + 1;
            Volatile.Write(ref *(long*)b, even);
            _sequence = even;
            return true;
        }
    }

    /// <summary>Force a future publish to resend every cached LUT slot.</summary>
    public void InvalidateSlotCache()
    {
        lock (_gate)
        {
            for (var i = 0; i < LutSlots; i++) _slotLuts[i] = null;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_view != IntPtr.Zero)
            {
                NativeMethods.UnmapViewOfFile(_view);
                _view = IntPtr.Zero;
            }
            if (_mapping != IntPtr.Zero)
            {
                NativeMethods.CloseHandle(_mapping);
                _mapping = IntPtr.Zero;
            }
        }
    }
}
