# Star Display / 星星扩展屏

实验性 Windows 扩展屏与 Android 4.0.4 接收端源码。**不是可直接安装的一体化成品**：需要自行构建、签名与配置；目前仅适合可信隔离局域网的研究测试，不得传输敏感画面。

## 组成

- `driver/`：基于 Microsoft Windows-driver-samples 的 IddSample 修改，提供一块 1280×800 / 800×1280 虚拟显示器。原代码为 Microsoft Public License (MS-PL)，见 `driver/LICENSE-MS-PL`；来源提交 `bc620750290b6bd463a8168ade5e54255ab9cac7`。保留原版权声明。
- `windows/Stardisplay.cs`：UDP 发现和 TCP 能力协商原型，未创建设备。
- `windows/FrameServer.cs`：已有虚拟屏的实验发送端，JPEG 变化区域与自适应节奏。需要 Windows .NET Framework C# 编译器及 `DeltaFrame.cs`、`AdaptivePacing.cs`。
- `android/`：API 15 接收端，局域网发现、能力协商和局部帧合成。需要 Android SDK 构建与个人测试签名，不包含密钥。

## 当前已知限制

PC 发现、显示驱动与发送器尚未整合为自动生命周期；断联不会自动移除虚拟显示器。未实现认证、加密、USB 图像传输、音频或通用分辨率。Windows 画面传输采用 JPEG，平板端未做正式性能验收。协议目前仅供实验；不要把 UDP 发现结果当作可信设备身份。

## 版本与提交约定

当前源码快照标记为 **0.8.0-dev**（与 Android 包版本 0.8 对齐），不是稳定版。每次改动：先记录问题/原因、改动范围和验证结果，再以 `类型: 结果` 为主题、正文写明 **Why / Change / Verify / Limitations** 的提交信息提交；未通过的功能不打稳定版标签。版本变化记录在 `CHANGELOG.md`。不得提交签名密钥、设备截图日志或未经审核的二进制产物。
