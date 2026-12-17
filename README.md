# Lumen · 显示器目视颜色校准

Lumen 是一个面向 Windows 的显示器目视颜色校准工具，**主要目标是校准屏幕颜色，尤其是白点（冷暖、绿—洋红偏移）与中性白/灰场的目视表现**。它通过白点平衡、CIE 1931 xy 色度坐标图、D65/D55–D75 日光参考、全屏白点色卡和 3D LUT，将设定的白点实时作用到所选显示器，帮助用户按自己的屏幕与环境进行目视校准。

**风格化调色是附带功能。** 曝光、对比度、高光/阴影、色相、饱和度、12 轴颜色和风格预设用于可选的创意微调，不是本项目的核心定位。图片对比页签也用于本机观察校准/调整前后的差异，不是云端修图或图片分享功能。

这里的“目视校准”是软件辅助的观察与调色，不是仪器计量认证：Lumen 不读取色度计，也不生成 ICC 色彩配置文件。界面使用暗色 Lightroom 风格，所有调整都直接作用于桌面输出，不抓屏、不覆盖窗口、不向游戏进程注入。

![Lumen 主界面](docs/screenshot.png)

> **先读兼容性：** Lumen 的 DWM 滤镜依赖未公开的 Windows 合成器内部结构。当前版本只在 **Windows 11 25H2 build 26200.9974 x64** 上做过运行验证；Windows 10、Windows 11 其他版本和 ARM64 不作为受支持环境。完整矩阵与判定依据见 [COMPATIBILITY.md](COMPATIBILITY.md)。

## 产品定位

- **主要功能 —— 显示器目视颜色校准，核心是白点**：逐屏、分别针对 SDR 与 WCG/HDR 浮点输出保存白点目标；用 Δu′/Δv′ 滑杆、可拖动的 CIE 1931 xy 色度图和全屏白点色卡进行目视调整。D65 是零偏移基准，D55–D75 是同一线性亮度的日光参照；目标白点与保护彩色独立于风格预设保存。
- **辅助观察工具 —— 中性灰、白场与真实色卡**：白点目视卡提供中性灰阶、连续灰阶与五块日光参照；ColorChecker 24 色卡用于观察常见颜色的变化；显示器信息窗口用于核对 EDID 与当前 HDR/WCG 状态。
- **附带功能 —— 风格化调色与预设**：曝光、影调、色彩、12 轴颜色、预设和图片对比属于可选扩展，服务于“看清”和“按喜好微调”。风格预设不移动白点校准；本版已移除与白点平衡重复的独立色温/色调风格滑杆，白点只保留一个控制来源。

## 功能

- **多屏独立**：每块屏独立保存开关、调色参数、白点校准和自定义预设；支持 SDR、WCG 和 HDR 活动模式的准确识别。
- **白点平衡校准（核心）**：独立于风格调色，逐屏幕区分 SDR 槽与 FP16 输出槽（WCG/HDR 共用）。在线性光中使用 CAT16，按 CIE 1976 `Δu′ / Δv′` 调整目标白点，保持亮度并预留高光余量，避免直接截断。可选“保护彩色”减少对高饱和颜色的影响。
- **白点色度坐标图**：白点平衡区用 **CIE 1931 2° xy 粉彩色度图**代替抽象坐标盘；背景颜色由各坐标的色度换算得到。图中标出 D65 基准环、D70 日光蓝环、D55–D75 日光轨迹、当前白点目标三角及蓝色偏移连线；顶部实时显示目标 `x / y`。可直接点击或拖动目标，也可继续用 Δu′/Δv′ 滑杆、方向键精调；虚线框对应现有的 `±0.020` 可调范围。
- **白点目视色卡**：大色块白场、六级中性灰阶、连续灰阶，以及等线性亮度的 **D55 / D60 / D65 / D70 / D75** 日光参照。推荐以全屏色卡目视微调：方向键调 `Δu′ / Δv′`，`Shift` 加速，`R` 重置，`Esc` 返回。
- **附带的风格调色**：曝光、对比度、高光、阴影、白色色阶、黑色色阶、色相、饱和度；12 个色轴分别调整色相、饱和度和亮度。这些是风格化工具，不用于替代白点校准。
- **显示器信息**：读取 EDID 显示制造商、型号/产品代码、序列号、生产日期、物理尺寸、接口与色深；DisplayConfig 提供分辨率、刷新率、位置、GDI/设备路径以及 SDR/WCG/HDR 活动高级颜色模式。可一键复制信息。
- **准确的 HDR / WCG 区分**：使用 Windows 11 `DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2.activeColorMode`，不会把 WCG 广色域误报为 HDR；旧版 Windows 接口无法区分时显示“未知”。
- **按住对比**：按住按钮或聚焦后按住空格键，临时切到恒等 LUT 预览未调色画面，松开恢复；不会切换 DWM 的直通路径，也不会重复发布刷新。
- **顶部预览页签**：显示器标题下方的页签在「色卡」「白点卡」「图片对比」之间切换；原来的小切换按钮已移除。
- **上传图片对比**：选择本机 PNG / JPEG / BMP / GIF / TIFF 图片（GIF 取首帧），或直接拖到窗口；拖动分割线比较左侧原图与右侧经过当前 SDR LUT 的软件模拟。图片只在本机内存中解码，最长边缩小到预览所需尺寸，不改写源文件、不上传、不持久化。预览是 sRGB/8-bit 软件模拟，与真实 HDR/WCG 输出、显卡驱动和 DWM 回读不保证逐像素一致。
- **预设、热键与托盘**：内置原始、暖阳、冷调、电影、复古胶片、鲜艳、清透、夜间柔光、黑白；支持自定义预设、`Ctrl+Alt+F` 全局开关、每屏开关、关闭到托盘。暖阳、冷调、复古胶片等只调整影调、色彩与色轴，**不移动中性白点**。
- **实时 3D LUT**：每个输出使用 33×33×33 RGBA32F LUT；SDR 在 sRGB 编码空间，FP16 输出在 BT.2020 PQ 空间。色卡和白点卡是固定 sRGB 矢量参考，只被真实 DWM 滤镜影响，不做软件预调色；只有图片对比页签显示软件 LUT 模拟。
- **已移除的重复功能**：色温、色调滑杆及其预设参数、转换器和引擎计算路径都已删除。白点冷暖与绿—洋红只由白点平衡统一控制，避免两个控制叠加后色度图显示的并非最终白点。旧设置 JSON 中遗留的 `Temperature` / `Tint` 字段读取时忽略，下次保存时不再写回。

## 兼容性摘要

| 环境 | 控制界面 / 调色 / 白点 / 信息 | DWM 实时滤镜 |
|---|---|---|
| **Windows 11 25H2 build 26200, x64** | 已验证 | 已验证（开发与发布验证基线） |
| Windows 11 24H2 / 23H2 / 22H2, x64 | 理论可运行，未实机验证 | 源码含分支和字节特征匹配，**不保证**；DWM 更新可能失配 |
| Windows 10 x64 | 不提供完整支持 | **不支持 / 未验证**；旧版高级颜色接口只能降级显示“未知” |
| Windows on ARM64 | 不支持 | 不支持，无 ARM64 原生钩子构建 |
| Windows Server | 未验证 | 未验证 |

- **唯一实机验证环境**：Windows 11 25H2 build 26200.9974 x64、双 4K 显示输出（一块 SDR/支持 HDR 但当前关闭，一块由 Windows 活动模式报告为 WCG、HDR 不受支持）。更多细节、检查方法与降级行为见 [COMPATIBILITY.md](COMPATIBILITY.md)。
- 滤镜失败时程序会报错并保持/回退到未启用状态，但 DWM 钩子属于系统级非官方扩展；不要在无人值守、关键工作或不符合游戏规则的场景直接启用。请先自行构建或使用发布包并备份系统，并阅读下方的反作弊说明。
- 其他 Windows 版本即使 UI 能启动，也不代表 DWM 内核兼容。每次 Windows 累积更新后都应重新验证。

## 反作弊兼容性说明

Lumen 是作用于显示器输出层的 DWM 合成滤镜：不打开或注入游戏进程，不修改游戏内存、文件或网络通信，也不读取或上传账号数据。但部分游戏的反作弊仍可能检测、限制外部显示滤镜或覆盖层，实际表现会随游戏、版本和配置变化。

- **ACE（Anti-Cheat Expert）**：按目前的使用情况可正常工作，尚未观察到 Lumen 被其拦截。这不代表未来版本或所有 ACE 游戏都保证兼容。
- **小蓝熊（Easy Anti-Cheat）**：看具体游戏和版本。有的游戏会禁用或拦截 Lumen，也有环境可以正常工作，不能一概而论。
- **其他或未来的反作弊**：未逐一验证，可能被禁用或限制。

**封号风险：** 按目前有限的实际使用情况，因 Lumen 触发封号的概率极低，尚未观察到因此封号的案例；但这是有限经验，不是“绝不封号”的保证，也无法据此给出统计概率。外部显示滤镜是否符合某个游戏的服务条款由游戏厂商决定。重要账号、正式比赛或规则禁止外部滤镜时，请关闭屏幕滤镜或不要使用，风险自行评估。

## 下载与运行

仓库源码需要自行构建，或从仓库的 **Releases** 获取打包版本。

1. 当前发布包为 **x64、框架依赖**，需要 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)。
2. 建议解压到普通可执行目录（例如 `C:\Program Files\Lumen`），去掉 Mark-of-the-Web/低完整性标签，再运行 `Lumen.exe`。
3. 程序需要管理员权限（UAC），因为滤镜要加载到桌面窗口管理器 `dwm.exe`；建议先退出其他屏幕滤镜。
4. 打开右上角“屏幕滤镜”。关闭窗口（X）只会缩到托盘；右键托盘图标选择 **退出并关闭滤镜** 才会卸载。若异常退出后残留内核，重新启动再从托盘正常退出即可。
5. 第一次使用建议先关闭 Windows 夜间模式/自动亮度、固定环境光，按个人需要做目视白点调整；没有色度计时不要把目视值当作 D65 实测结果。

## 白点平衡与日光参照

- 白点校准按显示器身份与输出槽保存；不会写入创作预设，也不会被“重置画面调整”清除。“重置当前模式”只重置选中屏幕的当前槽。
- `Δu′`、`Δv′` 范围 `±0.020`，精调步进 `0.0005`；中心是 sRGB/Rec.709 D65。色度图标尺为 CIE 1931 2° `xy`，控制仍保存在 CIE 1976 `u′v′`，两套坐标通过精确公式互换。图的底色只是固定亮度 sRGB 近似与粉彩化，用于辨认色区，不是校准图形或显示器测量结果；屏幕滤镜会同时作用于图内颜色。
- D55–D75 色块是**滤镜前的名义日光参照**，与白场基准使用同一线性亮度、75% 档的 8-bit 取整误差 < 0.4%。D60/D70 由 CIE 日光轨迹近似，不是独立的标准照明体数据表；这些色块不会自动改变校准目标。
- 真正的全局白点校正必然影响所有颜色。`保护彩色` 100% 时近中性色仍接受完整校正，高饱和原色基本不参与；这是观感折中，不是严格色度学校准。
- 本版没有集成色度计或 ICC 配置导入；白点与灰度判断仍需外部仪器或目视。

![白点色度图：D65 基准、D70 日光、偏移中的当前目标与可调范围](docs/whitepoint-chromaticity.png)

## 图片对比工作方式

- 选择「图片对比」页签后，点击「选择图片…」或把受支持图片拖到窗口。图片在原尺寸范围内按比例缩到最大 1280×720 的 BGRA 预览，透明图在黑底显示，动图只取首帧，不写回文件。
- 左侧原图为未调色基准；右侧按当前选中显示器的参数与**当前活动白点槽**生成软件预览 LUT：SDR 输出使用 SDR 白点槽，WCG/HDR 浮点输出使用 FP16 校准槽；并包含保护彩色、曝光、对比度、高光/阴影、色相、饱和度和 12 轴颜色。因此调整白点或保护彩色时，两类输出的图片预览都会实时重算。预览以 SDR 输入/输出编码做示意重采样，不等同于真实 BT.2020 PQ/HDR 像素输出、显示色域或面板实测。
- **为避免预览被 DWM 再套用一次 LUT**：图片对比页签且窗口处于活动状态时，实时滤镜 LUT 暂时换成恒等（不改保存的 FilterEnabled 设置，不动预设）；切回其他页签、最小化、切到别的程序或关闭窗口时立即恢复原 LUT。标题栏状态显示「对比暂挂」，页脚显示「图片对比 · 实时滤镜暂挂」。
- 「更换图片…」可重新选择，「移除」清除内存中的图片回到空状态；不提供云端上传。

## 显示器信息准确性

“当前显示模式”使用 `DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO_2` 返回的 `activeColorMode`：

- `0 = SDR`、`1 = WCG（广色域，SDR 亮度）`、`2 = HDR`；
- “HDR 支持”取 `highDynamicRangeSupported`；“HDR 已由用户请求”取 `highDynamicRangeUserEnabled`，因此可区分“硬件支持但未开启”“不支持 HDR 但处于 WCG”和“HDR 真正激活”；
- 旧版 `advancedColorEnabled` 对 WCG 和 HDR 都会为真，本版不再用它判定 HDR。
- 面板字段来自系统为该显示器保存的 EDID；缺失或不可解析时明确显示“不可用”，不补造字段。序列号等只在本机显示/复制，程序不联网上传。
- **WCG 不是 HDR**。WCG 与 HDR 在 Windows 合成器中都使用 FP16 scRGB，因而共享 Lumen 的浮点 LUT/白点槽；界面与日志会称其为 WCG/FP16，不称其为 HDR 显示器。

## 从源码构建

需要：

- Windows 11 x64（只有 25H2 build 26200 为验证基线）
- Visual Studio C++ 桌面工作负载（平台工具集 v145）、Windows SDK 10.0.26100
- .NET 10 SDK

```powershell
git clone <this-repository-url> Lumen
cd Lumen
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

`build.ps1` 依次编译 `native/lumen_filter`、`native/displaybridge`，发布框架依赖的 `dist/Lumen`，复制许可证并设置目录完整性标签。若要用本机已安装的运行时直接运行发布结果，可从 `dist\Lumen\Lumen.exe` 启动（仍建议复制到普通目录）。

自动检查（无需 DWM 注入）：

```powershell
dotnet run --project .\tools\WhitePointCheck\WhitePointCheck.csproj -c Release
dotnet run --project .\tools\ViewModelCheck\ViewModelCheck.csproj -c Release
dotnet run --project .\tools\MonitorInfoCheck\MonitorInfoCheck.csproj -c Release
dotnet run --project .\tools\ChartRenderCheck\ChartRenderCheck.csproj -c Release -- .\reports\chart-check main
```

`MonitorInfoCheck` 的合成 EDID 测试可在任意 Windows 机器运行；实时读取本机显示器只作信息检查，不会写入系统设置。`ChartRenderCheck` 用 720×405 / 1440×810 和主窗口 1380×880 / 1900×1180 离屏渲染复核文字清晰度、日光参照与各页签布局，单独渲染白点色度图的 D65、偏移及边界状态，并加载一张测试生成的彩色探针 PNG 渲染图片对比空状态和分割线状态。

## 项目结构

```
src/Lumen.App/             WPF 界面、视图模型、色卡、托盘、热键
src/Lumen.Core/            调色/白点数学、LUT、共享内存、显示器枚举、EDID、设置
native/lumen_filter/       DWM 滤镜与内置 MinHook 源码（GPL 衍生部分）
native/displaybridge/      DisplayConfig 枚举桥接（EDID 由托管层读取）
tools/WhitePointCheck/     白点/日光参照/色域数值回归（Core）
tools/ViewModelCheck/      每屏每模式槽位隔离回归（App）
tools/MonitorInfoCheck/    合成 EDID 与实时高级颜色状态检查
tools/ChartRenderCheck/    色卡、对照界面与主窗口离屏渲染检查
tools/SharedDump/          只读查看 LumenFilterShared 与本机期望 LUT 的差异
build.ps1                  一键构建、发布与许可证收集
docs/                      截图
```

## 日志与诊断

- 设置：`%LOCALAPPDATA%\Lumen\settings.json`
- 应用事件日志：`C:\DWMLOG\lumen_app.log`
- 滤镜内核日志：`C:\DWMLOG\dwm.log`
- 未处理异常：`%LOCALAPPDATA%\Lumen\error.log`
- 可选 `C:\DWMLOG\lumen_trace.on`、`lumen_readback.on`、`lumen_no_otmcycle.on`（需重新载入内核生效）用于开发诊断；这些日志可能包含显示器标识、设备路径和屏幕像素探针数据，公开贴日志前请自行脱敏。
- 从 GDI/DXGI 抓屏通常看不到后处理效果；验证滤镜需要 DWM 回读日志或外部仪器/目视。

## 已知限制与安全边界

- 不支持独占全屏：此类游戏不经过 DWM 合成，滤镜不会生效；窗口化或无边框窗口可用。受 DRM 保护的内容也可能绕过路径。
- DWM 是未公开接口。任何 Windows 更新、显卡驱动或合成路径变化都可能导致滤镜载入失败、画面异常或系统不稳定；本项目不对此提供兼容性保证。
- HDR/WCG 硬件识别依赖 Windows 与显示器 EDID/驱动报告；显示器的“支持 HDR”不等于当前 HDR 已开启。
- 曝光、影调、色彩与白点平衡是软件调色，不会提高面板物理色域或亮度；色度学常量使用 sRGB/BT.709 与 BT.2020 的标准近似矩阵。图片对比是 SDR 模拟示意，不能替代真实显示器测量。
- 本项目不提供任何明示或默示担保，详见许可证。

## 许可证与第三方

- 项目整体按 **GNU GPL v3** 分发，见 [LICENSE](LICENSE)。
- `native/lumen_filter` 派生自 [suborned/colordwm](https://github.com/suborned/colordwm)（其又派生自 ledoge/dwm_lut），保留其 GPL-3.0 许可及署名。
- 内置 [MinHook](https://github.com/TsudaKageyu/MinHook) 及其 HDE 代码，遵循 BSD 2-Clause 等上游条款，见 [LICENSE-MinHook.txt](LICENSE-MinHook.txt) 与 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。
- Windows、.NET、WPF、Visual Studio 为其各自权利人的商标/产品；本项目与微软、GitHub 无关联。
