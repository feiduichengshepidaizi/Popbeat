<div align="center">

# 弹一下 · Popbeat

**别人在修 Bug，我在把它移植到 Windows。**

鼓点一响，桌面上的视频小窗就被压扁，再像果冻一样弹回来。

[**下载 Windows x64 版**](https://github.com/feiduichengshepidaizi/Popbeat/releases/latest)　·　[使用说明](使用说明.txt)　·　[English](#english)

<img src="./preview.gif" width="560" alt="原版白块和青柠团子随节拍压扁、拉长、回弹的无声演示">

*左边是原版白块，右边是青柠团子。第三种外观，留给你正在看的视频。*

</div>

## 让视频蹦起来

1. 在 Edge 播放一段鼓点明显的视频。解压发布包，双击 `Popbeat.exe`。
2. 在「Edge 单页」点「选择标签页」。在打开的连接页点「选择视频标签页」，选中播放页，勾选共享标签页音频。
3. 保留连接页，切回视频。在面板选「视频小窗」→「只留小窗」。如果有多个 Edge 窗口，选择正在播放视频的那个。

不方便放声音时，点「节拍演示」就能先试试手感。想让**网页里的视频本身**也跟着弹，可以单独使用 [Edge 扩展](addon/使用说明.txt)。桌面版无需安装扩展。

| 想做什么 | 怎么做 |
| --- | --- |
| 把小窗挪到角落，调大一点 | 按住拖动，滚轮缩放 |
| 只看画面里的某一块 | 右键小窗 →「框选画面」，拖出选区并确认 |
| 漏拍，或连说话都在蹦 | 漏拍时调高灵敏度，触发太密时调低。弹跳幅度可以单独调 |
| 找回面板 | 双击小窗，或双击通知区图标 |
| 停止音频共享 | 关闭连接页，或在 Edge 点「停止共享」 |

### 为什么切到别的标签页，画面就变了？

声音来自你共享的**标签页**，画面取自所选 Edge **窗口里可见的播放器**。可以把视频单独拖成一个窗口，再去另一个窗口摸鱼。保持视频页完整显示，别最小化。画面内的弹幕、字幕和播放控件也会跟着弹。部分受保护内容可能无法显示或提供音频。

### 它听到了什么？

「Edge 单页」在浏览器本地分析音频。共享开始后立即停止视频轨，通过本机回环地址 `127.0.0.1` 传递拍点、音量、估计速度等数值。画面由 Windows 桌面合成器单独显示。工具不用麦克风，不录制音视频，也不把音视频上传到服务器。

## 自己编译

Windows 10 / 11 x64 · .NET Framework 4.8 · PowerShell

```powershell
.\src\build.ps1
.\src\Popbeat.exe
```

[桌面程序](src/) 使用 C# 和 WPF，[浏览器扩展](addon/) 使用 JavaScript。两者共用 [节拍检测器](addon/meter.js)。编译无需安装第三方依赖。[构建与测试说明](构建说明.txt) · [测试用例](tests/)

## 许可

**免费开源，随便玩。** Popbeat 采用 [0BSD 许可证](LICENSE)，包括 v1.2.0 的源码和发布包。欢迎修改、再发布、商用或收费分发，无需署名，也不要求公开改动。播放的视频和音乐不在授权范围内。

## English

**Popbeat makes a floating video bounce to the beat of a Microsoft Edge tab.** Choose a white block, a lime mascot, or the video itself.

1. [Download the Windows x64 ZIP](https://github.com/feiduichengshepidaizi/Popbeat/releases/latest), extract it and run `Popbeat.exe`. The interface is in Chinese.
2. Select **Edge 单页 → 选择标签页**. On the local connection page, click **选择视频标签页** and share your video tab with audio enabled.
3. Leave the connection page open. Switch back to the video and choose **视频小窗**. Right-click the mini player and select **框选画面** to crop manually.

Keep the player visible in its own Edge window. Drag to move, scroll to resize and double-click to reopen the controls. Close the connection page to stop sharing. Audio analysis runs locally. No microphone or extension is required for the desktop app.

### License

Popbeat is available under the [BSD Zero Clause License (0BSD)](LICENSE), including the v1.2.0 source and binaries. You can use, modify and redistribute it for free or for a fee, without attribution or publishing your changes. This license does not cover the media you play.
