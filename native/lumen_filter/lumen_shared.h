#pragma once

#include <cstddef>
#include <cstdint>

// Shared-memory contract between the Lumen WPF control app and the DWM filter
// DLL. Keep this layout in sync with Services/SharedLutClient.cs.
namespace lumen {

constexpr int kMaxMonitors = 4;
constexpr int kLutSize = 33;
constexpr int kFlavors = 2; // 0 = SDR sRGB, 1 = HDR BT.2020 PQ
constexpr int kLutSlots = kMaxMonitors * kFlavors;
constexpr int kLutFloatsPerSlot = kLutSize * kLutSize * kLutSize * 4; // RGBA
constexpr size_t kLutBlockBytes = (size_t)kLutFloatsPerSlot * sizeof(float);
constexpr size_t kLutDataOffset = 128;
constexpr size_t kTotalBytes = kLutDataOffset + kLutBlockBytes * kLutSlots;

constexpr uint32_t kMagic = 0x454D554C; // 'LUME' little-endian
constexpr uint32_t kVersion = 1;
constexpr uint32_t kFlagFilterEnabled = 1u;
constexpr uint32_t kFlagMonitorEnabled = 1u;

// Local\ is per logon session. dwm.exe and the control app run in the same
// session, so no cross-session naming is needed.
constexpr wchar_t kMappingName[] = L"Local\\LumenFilterShared";

struct SharedMonitor {
    int32_t left;
    int32_t top;
    uint32_t flags;
    uint32_t reserved;
};

struct SharedHeader {
    int64_t sequence;                 // offset 0: seqlock, even = stable
    uint32_t magic;                   // offset 8
    uint32_t version;                 // offset 12
    uint32_t lutSize;                 // offset 16
    uint32_t flags;                   // offset 20: kFlagFilterEnabled
    uint32_t monitorCount;            // offset 24
    uint32_t reserved0;               // offset 28
    SharedMonitor monitors[kMaxMonitors]; // offset 32, 16 bytes each
    uint32_t slotStamps[kLutSlots];   // offset 96, bumped when a slot changes
};

static_assert(offsetof(SharedHeader, sequence) == 0, "sequence offset changed");
static_assert(offsetof(SharedHeader, magic) == 8, "magic offset changed");
static_assert(offsetof(SharedHeader, monitors) == 32, "monitors offset changed");
static_assert(offsetof(SharedHeader, slotStamps) == 96, "stamps offset changed");
static_assert(sizeof(SharedHeader) == kLutDataOffset, "SharedHeader must fill the first 128 bytes");

inline size_t LutSlotOffset(int slot) {
    return kLutDataOffset + (size_t)slot * kLutBlockBytes;
}

} // namespace lumen
