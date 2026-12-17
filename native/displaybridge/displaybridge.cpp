#include <windows.h>
#include <cstdio>
#include <cstring>
#include <vector>

#pragma pack(push, 4)
struct BridgeMonitor {
    int left;
    int top;
    int width;
    int height;
    int refresh;
    int hdr;
    int primary;
    int hdrSupported;
    int hdrUserEnabled;
    int wideColorSupported;
    int wideColorUserEnabled;
    int advancedColorSupported;
    int advancedColorActive;
    int activeColorMode;       // -1 unknown, 0 SDR, 1 WCG, 2 HDR
    int colorEncoding;
    int bitsPerColorChannel;
    int advancedInfoVersion;   // 2 = INFO_2, 1 = INFO, 0 = query failed
    wchar_t name[64];
    wchar_t path[256];
    wchar_t gdi[32];
};
#pragma pack(pop)

static int queryPaths(UINT32 flags, std::vector<DISPLAYCONFIG_PATH_INFO>& paths,
                      std::vector<DISPLAYCONFIG_MODE_INFO>& modes, DISPLAYCONFIG_TOPOLOGY_ID& topo) {
    UINT32 pathCount = 0, modeCount = 0;
    LONG rc = GetDisplayConfigBufferSizes(flags, &pathCount, &modeCount);
    if (rc != 0) return (int)rc;
    paths.resize(pathCount);
    modes.resize(modeCount);
    UINT32 pathIn = pathCount, modeIn = modeCount;
    rc = QueryDisplayConfig(flags, &pathIn, paths.data(), &modeIn, modes.data(), &topo);
    if (rc != 0) return (int)rc;
    paths.resize(pathIn);
    modes.resize(modeIn);
    return 0;
}

extern "C" __declspec(dllexport) int __stdcall LumenEnumerateMonitors(BridgeMonitor* out, int maxCount) {
    if (out == nullptr || maxCount <= 0) return -1;

    std::vector<DISPLAYCONFIG_PATH_INFO> paths;
    std::vector<DISPLAYCONFIG_MODE_INFO> modes;
    DISPLAYCONFIG_TOPOLOGY_ID topo = {};
    int rc = queryPaths(QDC_ONLY_ACTIVE_PATHS, paths, modes, topo);
    if (rc != 0) {
        rc = queryPaths(QDC_DATABASE_CURRENT, paths, modes, topo);
    }
    if (rc != 0) {
        rc = queryPaths(QDC_DATABASE_CURRENT | QDC_VIRTUAL_MODE_AWARE, paths, modes, topo);
    }
    if (rc != 0) return -(rc == 0 ? 1 : rc);

    int count = 0;
    for (const auto& p : paths) {
        if (count >= maxCount) break;
        if (!p.targetInfo.targetAvailable) continue;
        UINT32 srcIndex = p.sourceInfo.modeInfoIdx & 0xFFFF;
        if (srcIndex >= modes.size()) continue;
        const auto& m = modes[srcIndex];
        if (m.infoType != DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE) continue;
        if (m.sourceMode.width == 0 || m.sourceMode.height == 0) continue;

        DISPLAYCONFIG_TARGET_DEVICE_NAME target = {};
        target.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME;
        target.header.adapterId = p.targetInfo.adapterId;
        target.header.id = p.targetInfo.id;
        target.header.size = sizeof(target);
        LONG trc = DisplayConfigGetDeviceInfo(&target.header);

        DISPLAYCONFIG_SOURCE_DEVICE_NAME source = {};
        source.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME;
        source.header.adapterId = p.sourceInfo.adapterId;
        source.header.id = p.sourceInfo.id;
        source.header.size = sizeof(source);
        LONG srcRc = DisplayConfigGetDeviceInfo(&source.header);

        BridgeMonitor& bm = out[count];
        memset(&bm, 0, sizeof(bm));
        bm.left = m.sourceMode.position.x;
        bm.top = m.sourceMode.position.y;
        bm.width = (int)m.sourceMode.width;
        bm.height = (int)m.sourceMode.height;
        bm.refresh = p.targetInfo.refreshRate.Denominator != 0
            ? (int)((p.targetInfo.refreshRate.Numerator + p.targetInfo.refreshRate.Denominator / 2) /
                    p.targetInfo.refreshRate.Denominator)
            : 0;
        bm.primary = (bm.left == 0 && bm.top == 0) ? 1 : 0;
        bm.activeColorMode = -1;
        bm.colorEncoding = -1;

        // GET_ADVANCED_COLOR_INFO only says that some kind of advanced colour
        // is active. On Windows 11 that is also true for wide-colour-gamut
        // (WCG) desktops, not only HDR. INFO_2 exposes the real active mode.
        DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2 adv2 = {};
        adv2.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO_2;
        adv2.header.adapterId = p.targetInfo.adapterId;
        adv2.header.id = p.targetInfo.id;
        adv2.header.size = sizeof(adv2);
        LONG arC2 = DisplayConfigGetDeviceInfo(&adv2.header);
        if (arC2 == 0) {
            bm.advancedInfoVersion = 2;
            bm.advancedColorSupported = adv2.advancedColorSupported ? 1 : 0;
            bm.advancedColorActive = adv2.advancedColorActive ? 1 : 0;
            bm.hdrSupported = adv2.highDynamicRangeSupported ? 1 : 0;
            bm.hdrUserEnabled = adv2.highDynamicRangeUserEnabled ? 1 : 0;
            bm.wideColorSupported = adv2.wideColorSupported ? 1 : 0;
            bm.wideColorUserEnabled = adv2.wideColorUserEnabled ? 1 : 0;
            bm.activeColorMode = (int)adv2.activeColorMode;
            bm.colorEncoding = (int)adv2.colorEncoding;
            bm.bitsPerColorChannel = (int)adv2.bitsPerColorChannel;
            bm.hdr = adv2.activeColorMode == DISPLAYCONFIG_ADVANCED_COLOR_MODE_HDR ? 1 : 0;
        } else {
            // Compatibility fallback for older Windows builds. INFO v1 cannot
            // distinguish WCG from HDR, so leave activeColorMode unknown and
            // do not claim HDR is active. Report whether advanced colour was
            // merely enabled/supported instead.
            DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO adv = {};
            adv.header.type = DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO;
            adv.header.adapterId = p.targetInfo.adapterId;
            adv.header.id = p.targetInfo.id;
            adv.header.size = sizeof(adv);
            LONG arC = DisplayConfigGetDeviceInfo(&adv.header);
            if (arC == 0) {
                bm.advancedInfoVersion = 1;
                bm.advancedColorSupported = adv.advancedColorSupported ? 1 : 0;
                bm.advancedColorActive = adv.advancedColorEnabled ? 1 : 0;
                bm.colorEncoding = (int)adv.colorEncoding;
                bm.bitsPerColorChannel = (int)adv.bitsPerColorChannel;
            } else {
                bm.advancedInfoVersion = 0;
            }
        }
        if (trc == 0) {
            wcsncpy_s(bm.name, target.monitorFriendlyDeviceName, _TRUNCATE);
            wcsncpy_s(bm.path, target.monitorDevicePath, _TRUNCATE);
        }
        if (srcRc == 0) {
            wcsncpy_s(bm.gdi, source.viewGdiDeviceName, _TRUNCATE);
        }
        count++;
    }
    return count;
}
