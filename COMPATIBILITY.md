# 系统兼容性与验证边界

本文件记录 Lumen 2.4.0 的兼容性核对结果。**“源码里有分支”“能够编译”不等于“已在对应系统验证”**，下文严格区分。

## 结论摘要

| 系统 / 架构 | 界面、调色数学、白点、EDID 查看 | DWM 实时滤镜（`lumen_filter.dll`） |
|---|---|---|
| **Windows 11 25H2 build 26200.9974, x64** | 已验证 | **已实机验证，唯一支持基线** |
| Windows 11 24H2 build 26100, x64 | 未实机验证 | 源码保留 24H2 分支和特征码；**未验证，不保证** |
| Windows 11 23H2 / 22H2, x64 | 未实机验证 | 源码保留 23H2/legacy Win11 分支；**未验证，不保证** |
| Windows 10 x64 | 未验证；WPF/.NET 10 理论上可构建，但未发布支持 | **不支持**：不能假定 legacy DWM 特征码可用 |
| Windows on ARM64 | 不支持 | 不支持（原生滤镜只构建 x64） |
| Windows Server | 未验证 | 未验证 |

这里仅确认了开发机实际运行环境。没有 Windows 10/11 多版本虚拟机矩阵、不同 GPU 厂商矩阵或 HDR 实物认证设备的完整复测，因此不宣称“全 Windows 通用”。

## 已实机确认的内容

验证机：Windows 11 25H2 build 26200.9974，x64，双 3840×2160 显示输出。

- WPF 界面、33³ LUT、白点 CAT16、D55–D75 参照色、CIE 1931 色度图、图片对比与分割预览的数值/离屏渲染测试通过。
- DWM 注入与实时调色在 25H2 基线上验证；发布包内含与源码一致的 `lumen_filter.dll`、`LumenDisplayBridge.dll`。
- EDID 解析在该机两块屏上成功读取；合成 EDID 单元验证涵盖 PNP、型号、序列号、日期、尺寸、接口/色深和错误数据。
- DisplayConfig `GET_ADVANCED_COLOR_INFO_2` 直接返回值的核对结果：
  - 一块屏：`activeColorMode = SDR (0)`，`hdrSupported = true`，`hdrUserEnabled = false`；模型上正确表示为“支持 HDR，但当前未开启”。
  - 另一块屏：`activeColorMode = WCG (1)`，`hdrSupported = false`，`hdrUserEnabled = false`，`wideColorSupported = true`，`wideColorUserEnabled = true`；模型上正确表示为“WCG 已启用、HDR 不支持/未开启”。
- 包内的 `LumenDisplayBridge.dll` 按 Windows SDK 10.0.26100 构建。

## 各功能的最低要求与降级

| 功能 | 依赖 | 旧系统 / 缺失数据时的行为 |
|---|---|---|
| 主界面与参数模型 | .NET 10 Desktop Runtime、Windows Desktop WPF | 未验证平台不保证可启动 |
| 颜色与白点计算 | 纯托管代码，无 OS 版本 API | 可测试；不依赖 DWM |
| 白点全屏色卡 | WPF、选中显示器坐标 | 无 HDR 也可用；色块是滤镜前名义 sRGB，实际屏幕滤镜仍会作用于它 |
| 显示器尺寸/厂商/接口 | Windows 注册表中的显示器 EDID | EDID 缺少或非法时显示“不可用”，不编造 |
| HDR / WCG 精确识别 | Windows 11 的 `DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2`（type 15） | 不支持时退到旧 `GET_ADVANCED_COLOR_INFO`；旧接口分不清 WCG/HDR，故 `activeColorMode` 记为未知，界面显示“未知”，不把 `advancedColorEnabled` 当作 HDR |
| DWM 滤镜 | 管理员权限；特定 build 的 dwmcore 函数字节特征与对象布局 | 找不到完整所需函数集时初始化失败并报错；**不会宣称可安全用于其他 build** |

## 版本检查在源码中的位置

- `native/lumen_filter/dllmain.cpp`：以 `VerifyVersionInfo` 区分 25H2(26200+)、24H2(26100+)、23H2(22621+)、其他 Windows 11(22000+)和更早系统；25H2/24H2 使用不同的 hook 入口和字节特征，只有必需的 `Present`、direct-flip 相关函数均找到才继续。
- `native/displaybridge/displaybridge.cpp`：先调用 Windows 11 的 `GET_ADVANCED_COLOR_INFO_2`，失败才退回旧版 `GET_ADVANCED_COLOR_INFO`。这是 Win32 的降级路径，不等于旧 DWM 滤镜受支持。
- `.NET` 目标：`net10.0-windows`、x64；仓库不发布 ARM64 版本。

## 使用建议

1. 仅在 Windows 11 25H2 build 26200 系列上运行 DWM 实时滤镜；其他系统请不要把“UI 能打开”理解为滤镜可用。
2. 每次安装 Windows 累积更新、更换显卡驱动或切换 HDR/WCG/独占全屏模式后重新验证；异常时先退出托盘关闭滤镜。
3. 准备系统还原点；重要工作、正式比赛或规则禁止外部显示滤镜的场景不要启用。ACE 目前可正常工作，小蓝熊（EAC）等反作弊依游戏而异，可能禁用滤镜；实际账号风险需自行评估，可在标题栏关闭“屏幕滤镜”仅使用目视参考和信息窗口。
4. 如果需要在其他 Windows 版本上扩展支持，应新增对应 build 的实机回读测试并单独声明；不要复用未经核对的字节特征。
