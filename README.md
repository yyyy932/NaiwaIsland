# 奶娃灵动岛

常驻 Windows 桌面顶部的奶蛙小工具。点击主岛展开清单和控制面板，在同一个窗口里切换音乐、消息和常用工具。

**[下载 Windows x64 便携版](https://github.com/yyyy932/NaiwaIsland/releases/latest/download/NaiwaIsland-Windows.zip)** · [发布说明](https://github.com/yyyy932/NaiwaIsland/releases/latest) · [使用说明](使用说明.txt)

## 运行

建议使用 Windows 11 或 Windows 10 20H1 及以上版本，需要 .NET Framework 4.8。请退出正在运行的版本，把整个压缩包解压到新文件夹，再双击 `NaiwaIsland.exe`。保留旁边的 DLL 和 `engine` 文件夹。程序未进行代码签名。

右键主岛可退出。需要开机启动时，按 `Win + R`，打开 `shell:startup`，把程序快捷方式放入该目录。

## 功能

- **日程清单**支持时间、提醒和每周重复。点击左侧标题查看全部事项，滚动浏览，勾选完成。
- **桌面控制**提供倒计时、音量、静音、亮度、IP 位置、熄屏和蓝牙设备电量。亮度和电量显示取决于硬件支持。
- **音乐**支持切歌、播放暂停、进度跳转和本地 LRC 同步歌词。时间轴及跳转需要播放器支持 Windows 媒体会话。
- **通知**可查看、逐条移除或清空灵动岛里的消息。首次使用可右键主岛选择「通知权限」。
- **笔记、剪贴板和文件**支持写笔记、将剪贴板文本插入笔记、拖入文件暂存和多选拖出。
- **离线框选翻译**可识别照片和截图里的中英文，支持简体中文、英语、日语、韩语、法语五种目标语言。遇到小字、浅色字或漏字，点「增强重识」可重新处理同一选区。默认使用内置 PP-OCRv6 模型，备用的 Windows OCR 需要对应语言包。
- **AI 额度**可读取本机 Codex 记录。Claude、Gemini 和 Grok 仅在检测到兼容且有效的本地用量快照时出现。

## 数据和权限

笔记、日程、设置、歌词和通知隐藏记录保存在 `%LOCALAPPDATA%\NaiwaIsland`。文件置物架只保留路径。剪贴板历史默认关闭，可在设置中开启，最多保留最近 30 条文本，关闭记录或退出即清空。

框选识别和翻译在本机完成。AI 额度页读取本地记录，不代为登录。IP 位置功能会向 `https://my.ippure.com/v1/info` 请求当前公网 IP 信息。

## 从源码构建

在 64 位 Windows PowerShell 中运行以下命令。

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

构建脚本使用 .NET Framework 编译器和 Windows Runtime 元数据，首次构建时会从 NuGet 下载缺少的依赖并校验 SHA-256。离线构建可先将同版本便携包根目录下的六个 DLL 放入源码目录。

构建结果为仓库根目录下的 `NaiwaIsland.exe`。运行离线识别和翻译还需将同版本便携包中的 `engine` 目录复制到程序旁。仓库包含识别和翻译脚本，完整的 Python 运行环境和模型随便携版提供。

## 致谢

部分功能参考[岛仔](https://github.com/Renly1994/xiaotang-daozai/tree/ae17966)的实现。相关许可见 [Daozai-MIT.txt](Daozai-MIT.txt)。照片识别使用 [RapidOCR](https://github.com/RapidAI/RapidOCR)、[PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 和 [ONNX Runtime](https://github.com/microsoft/onnxruntime)。相关组件及模型许可见 [licenses](licenses/) 和便携版的 `engine/ocr_lib`。
