# 奶娃灵动岛

奶娃灵动岛是一个常驻 Windows 桌面顶部的工具。点击主岛可打开常用控制，音乐、通知和小笔记本也有各自的副岛。

**[下载 Windows 便携版](../../releases/latest)**

## 使用方法

1. 在发布页的 **Assets** 下载 `NaiwaIsland-Windows.zip`。
2. 解压后双击 `NaiwaIsland.exe`。建议使用 Windows 11 或 Windows 10 20H1 及更新版本。
3. 右键主岛可退出。想在登录后自动启动，可以按 `Win + R`，打开 `shell:startup`，将程序快捷方式放入该目录。

## 功能

- **主岛**提供倒计时、音量和静音、亮度、IP 位置与熄屏。亮度控制取决于显示设备是否支持。
- **音乐副岛**可查看正在播放的曲目，并控制支持 Windows 媒体会话的播放器。
- **通知副岛**可展开查看消息、逐条移除或清空。首次使用可右键主岛选择「通知权限」。清空作用于灵动岛的列表。
- **笔记副岛**收起时显示笔形图标。点击后可以编辑文字，使用目录打开旧笔记，或保存、删除当前页。也支持 `Ctrl + S`。

笔记和通知隐藏记录保存在当前账号的 `%LOCALAPPDATA%\NaiwaIsland` 下。使用 IP 位置功能时，程序会请求 `https://my.ippure.com/v1/info`。

## 从源码构建

在带有 .NET Framework 4.x 编译器和 Windows Runtime 元数据的 64 位 Windows 上，用 PowerShell 运行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

输出为仓库目录下的 `NaiwaIsland.exe`。按钮图标和背景素材已嵌入可执行文件。
