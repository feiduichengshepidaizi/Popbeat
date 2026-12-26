<div align="center">

# 弹一下 · Popbeat

**别人在修 Bug，我在把它移植到 Windows。**

鼓点一响，桌面小窗就被压扁，再像果冻一样弹回来。

[**下载 Windows x64 版**](https://github.com/feiduichengshepidaizi/Popbeat/releases/latest)　·　[使用说明](使用说明.txt)　·　[English](#english)

<img src="./character-preview.gif" width="640" alt="吐舌团子以 130 BPM 跟拍，脚底站稳，脑袋压扁再弹起，发梢随后甩动">

*v1.3.0 新来的「吐舌团子」。两只脚都没动，头发忙坏了。*

</div>

## 让她跟着视频蹦

1. 解压下载的 ZIP，双击 `Popbeat.exe`。想先看上面的动作，选「吐舌团子」和「节拍演示」，把速度调到 130 BPM。演示是无声的。
2. 在 Edge 播放一段鼓点明显的视频。点「Edge 单页」，如果已经在这个模式，点「选择标签页」。在打开的连接页点「选择视频标签页」，选中播放页，勾选共享标签页音频。
3. 保留连接页，切回视频。面板显示「单页跟拍」后，点「只留小窗」。想让**视频画面**跟着弹，就先选「视频小窗」。如果有多个 Edge 窗口，选正在播放视频的那个。

<details>
<summary>还有两位老朋友，原版白块和青柠团子</summary>

<p align="center"><img src="./preview.gif" width="560" alt="原版白块和青柠团子随节拍压扁、拉长、回弹的无声演示"></p>

</details>

桌面版无需安装扩展。想让**网页里的视频本身**跟着弹，可以单独使用 [Edge 扩展](addon/使用说明.txt)。

| 想做什么 | 怎么做 |
| --- | --- |
| 挪到角落，再调大一点 | 拖动小窗，滚轮缩放。吐舌团子会尽量把脚留在原地，靠边时给发梢留点空间 |
| 只看画面里的某一块 | 右键视频小窗 →「框选画面」，拖出选区并确认。点「自动识别」恢复跟随 |
| 漏拍，或连说话都在蹦 | 漏拍时调高灵敏度，触发太密时调低。弹跳幅度可以单独调 |
| 找回面板或小窗 | 双击小窗或通知区图标打开面板。右键通知区图标 →「小窗归位」 |
| 停止音频共享 | 关闭连接页，或在 Edge 点「停止共享」。暂停小窗仍会保持连接 |

### 这版还改了什么？

- 同一份 Edge 用户配置下，一次只让一个连接页跟拍。切换视频前，先在原连接页停止共享。过期的拍点会跳过，免得切回窗口时一口气补蹦。
- 重选同一视频窗口时保留有效选区。窗口尺寸变化时先隐藏旧画面，手动框选的区域需要重新选。
- 预览和桌面角色共用一套动作数据，静止时减少刷新。暂停、节拍演示和单页跟拍时，程序会停止读取系统音量。

### 为什么切到别的标签页，画面就变了？

声音来自你共享的**标签页**，画面取自所选 Edge **窗口里可见的播放器**。可以把视频单独拖成一个窗口，再去另一个窗口摸鱼。保持播放器完整显示，别最小化。画面内的弹幕、字幕和播放控件也会跟着弹。部分受保护内容可能无法显示或提供音频。

### 它听到了什么？

「Edge 单页」在浏览器本地分析音频。共享开始后立即停止视频轨，通过本机回环地址 `127.0.0.1` 传递拍点、音量、估计速度等数值。画面由 Windows 桌面合成器单独显示。工具不用麦克风，不录制音视频，也不把音视频上传到服务器。

## 自己编译

Windows 10 / 11 x64 · .NET Framework 4.8 · PowerShell

```powershell
.\src\build.ps1
.\src\Popbeat.exe
```

想直接看无声演示，第二行换成 `.\src\Popbeat.exe --demo`。

[桌面程序](src/) 使用 C# 和 WPF，[浏览器扩展](addon/) 使用 JavaScript。两者共用 [节拍检测器](addon/meter.js)。编译无需安装第三方依赖。[构建与测试说明](构建说明.txt) · [测试用例](tests/)

## 许可

**代码免费开源，随便玩。** Popbeat 的程序代码采用 [0BSD 许可证](LICENSE)。欢迎修改、再发布、商用或收费分发，无需署名，也不要求公开改动。

「吐舌团子」插图基于社区视频截图二次绘制。代码许可不涵盖角色贴图 [Blep.png](src/Blep.png)、[角色预览动图](character-preview.gif) 等包含该角色的图像，也不涵盖你播放的视频和音乐。

## English

**Popbeat makes a Windows desktop widget bounce to the beat of a Microsoft Edge tab.** Choose a white block, a lime mascot, the video itself, or the new tongue-out mascot **吐舌团子** in v1.3.0.

1. [Download the Windows x64 ZIP](https://github.com/feiduichengshepidaizi/Popbeat/releases/latest), extract it and run `Popbeat.exe`. The interface is in Chinese. Try **节拍演示** at 130 BPM for a silent demo.
2. Play a video in Edge. Click **Edge 单页**, or **选择标签页** if that mode is already active. On the connection page, click **选择视频标签页** and share your video tab with audio enabled.
3. Leave the connection page open. Choose **吐舌团子** for the mascot or **视频小窗** for the video, then **只留小窗** to hide the controls. Drag to move, scroll to resize and double-click to reopen the controls.

Video mode shows the player visible in the selected Edge window. Keep it in its own window and avoid minimizing it. Right-click the mini player and choose **框选画面** to crop manually. Re-selecting the same window preserves a valid crop. If you resize the source window, redraw your manual selection.

Use one active connection page per Edge profile. Close it to stop sharing before choosing another tab. Popbeat skips stale beats and reduces refreshes when idle. Audio analysis runs locally. The desktop app requires no microphone or extension.

To build on Windows 10 or 11 x64 with .NET Framework 4.8, run `.\src\build.ps1` in PowerShell from the repository root. Launch `.\src\Popbeat.exe --demo` to try the mascot.

### License

The code uses the [BSD Zero Clause License (0BSD)](LICENSE). You can use, modify and redistribute the code for free or for a fee, without attribution or publishing your changes.

The tongue-out mascot was redrawn from a screenshot of a community video. The code license excludes [Blep.png](src/Blep.png), the [animated preview](character-preview.gif), other images featuring this character and any media you play.
