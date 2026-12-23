<p align="center">
  <img src="dotnet/src/CedroModernDock/Assets/branding/nexus-256.png" alt="Zerio Dock" width="84">
</p>

<h1 align="center">Zerio Dock</h1>

<p align="center">在 Windows 屏幕底部，集中管理常用应用、运行窗口和文件夹。</p>
<p align="center">
  <a href="https://github.com/Ethan-YangHZ/Zerio-Dock/releases/download/v1.3.2/ZerioDock-1.3.2-x64.msi"><strong>下载 Windows x64 安装包</strong></a>
  · <a href="https://github.com/Ethan-YangHZ/Zerio-Dock/releases/tag/v1.3.2">版本说明与校验值</a>
  · <a href="#从源码构建">从源码构建</a>
</p>

## 从启动到切换

把每天都要用的应用固定在左侧。通过其他方式打开的未固定应用会出现在中间，右侧留给文件夹、回收站和最小化窗口。

- **切换窗口**　单击应用图标切换窗口。通过右键菜单选择同一应用下的不同窗口。
- **收起与还原**　用神奇效果衔接窗口与 Dock。可以选择保留独立缩略图，或把窗口收进应用图标。
- **整理图标**　拖动固定应用调整顺序，拖出 Dock 取消固定。可分别设置图标大小、间距和悬停放大幅度。
- **打开启动台**　搜索应用和桌面文件，使用右键菜单重命名、复制或打开文件所在位置。
- **腾出屏幕空间**　开启自动隐藏后，将鼠标移到屏幕底部即可唤出 Dock。

## 安装与使用

1. 下载 [ZerioDock-1.3.2-x64.msi](https://github.com/Ethan-YangHZ/Zerio-Dock/releases/download/v1.3.2/ZerioDock-1.3.2-x64.msi)。适用于 64 位 Windows，已包含 .NET 运行时。
2. 如有正在运行的旧版，请先从系统托盘退出。打开安装向导，选择磁盘和安装文件夹，按提示完成安装。安装需要管理员权限。
3. 从开始菜单启动 Zerio Dock，在托盘菜单打开设置。修改会自动保存。

安装包未签名。可在下载目录运行以下命令，核对结果与 [发布页](https://github.com/Ethan-YangHZ/Zerio-Dock/releases/tag/v1.3.2) 的 SHA-256 是否一致。

```powershell
Get-FileHash .\ZerioDock-1.3.2-x64.msi -Algorithm SHA256
```

| 默认快捷键 | 功能 |
| --- | --- |
| <kbd>Alt</kbd> + <kbd>C</kbd> | 打开或收起启动台 |
| <kbd>Ctrl</kbd> + <kbd>Alt</kbd> + <kbd>D</kbd> | 隐藏并禁止从边缘唤出 Dock，再按一次恢复原有显示规则 |

## 界面预览

| 外观与窗口收纳 | 自定义全局快捷键 |
| :---: | :---: |
| [![图标排列、悬停放大与窗口收纳](docs/appearance.png)](docs/appearance.png) | [![启动台与 Dock 快捷键](docs/shortcuts.png)](docs/shortcuts.png) |

## 从源码构建

在 Windows 上安装 .NET 9 SDK，在仓库根目录使用 PowerShell 执行以下命令。界面使用 Avalonia 11，Windows 平台适配和核心逻辑位于 [dotnet/src](dotnet/src)。

```powershell
dotnet build .\dotnet\CedroModernDock.sln -c Release
dotnet test .\dotnet\CedroModernDock.sln -c Release --filter "Category!=LocalIntegration"
```

本地集成测试依赖已安装应用和快捷方式。运行这类测试时，可用 `ZERIO_DOUBAO_` 或 `ZERIO_STUDY_` 前缀加 `LAUNCHER`、`PAYLOAD`、`SHORTCUT` 分别指定启动程序、实际程序和快捷方式的完整路径。

### 生成 MSI

首次打包需要安装 WiX 5.0.2 及 UI、Util 扩展。若只装了 .NET 9，可为当前终端设置运行时向前兼容。

```powershell
$env:DOTNET_ROLL_FORWARD = 'Major'
dotnet tool install --global wix --version 5.0.2
wix extension add -g WixToolset.UI.wixext/5.0.2
wix extension add -g WixToolset.Util.wixext/5.0.2
.\dotnet\installer\build.ps1
```

安装包输出至 `artifacts\`。打包脚本和向导定义见 [dotnet/installer](dotnet/installer)。

## 许可

[GPL-3.0](LICENSE) · [版权与修改说明](NOTICE.md) · [第三方声明](dotnet/THIRD-PARTY-NOTICES)
