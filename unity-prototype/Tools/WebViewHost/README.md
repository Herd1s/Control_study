# Windows 原生 Python 编辑区宿主

`ControlLabWebView.dll` 将真实 WebView2 子窗口放进 ControlLab Windows Player 的客户区。它不做截图回传或纹理绘制；键盘、文本选择和输入法由浏览器原生窗口接收。Unity 通过 `PidWebView` 发送 JSON、读取网页返回的 JSON，浏览器不会回调 Unity 对象。

WebView2 通知 GPU 子进程退出时，宿主保留页面和 Python 进程，等待浏览器自行恢复图形显示。主浏览器、渲染页面或未知进程的错误仍走原有报错流程。详见 [Microsoft 的 WebView2 进程事件说明](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-related-events#the-gpu-process-has-exited-unexpectedly)。

## 构建与依赖

需要 Windows 10 或更高版本、Visual Studio 2022 的 C++ 桌面开发工具（v143）。在 Unity 工程根目录执行：

```powershell
.\Tools\WebViewHost\Build-WebViewHost.ps1
```

脚本下载并校验固定 NuGet 包 `Microsoft.Web.WebView2` **1.0.3800.47**，构建 x64 DLL 后复制至 `Assets/Plugins/x86_64/ControlLabWebView.dll`。SDK 与构建缓存不提交。当前使用静态 C++ 运行库和静态 `WebView2Loader`，因此不额外携带 `WebView2Loader.dll` 或 VC++ 运行库安装器。

- SDK 原包：[NuGet Microsoft.Web.WebView2 1.0.3800.47](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.3800.47)
- 原包 SHA-256：`56C9F26BDD07916A2D1949FB58A5C7E434DFA1173577DCA879206050C4E718DB`
- SDK 原始许可与声明保留为 `WebView2-SDK-LICENSE.txt`、`WebView2-SDK-NOTICE.txt`。构建脚本将其与自有 `ControlLabWebView-NOTICE.txt` 同步至 `Assets/StreamingAssets/ThirdPartyNotices/WebViewHost`，随 Player 交付；安装器脚本会核对它们。

学生电脑还需要安装 **Microsoft Edge WebView2 Runtime**。本 DLL 使用 Evergreen Runtime，缺失时通过 `Error` 返回错误，不自动联网下载。ControlLab 安装器会先检查 Runtime；缺失时才运行随包附带的微软 Bootstrapper，并联网取得完整 Runtime。下载验证脚本 `Fetch-WebView2Runtime.ps1` 不执行安装器，详细流程见 `Packaging/Windows/README.md`。这里固定的是构建用 SDK，运行时依旧由系统更新。浏览器资源来自软件自己的 HTTP loopback 服务，初始化地址须为 `http://127.0.0.1:端口/…` 或 `http://localhost:端口/…`，不加载远程编辑器页面。

## 接口与线程

`Assets/ControlLab/Scripts/PidWebView.cs` 的构造不产生窗口。所有公开方法均由 Unity 主线程调用。

| 接口 | 含义 |
| --- | --- |
| `Initialize(url, userDataDirectory)` | 启动异步创建。返回 true 表示已接受，不代表页面或 Python 已加载 |
| `IsSupported` | 当前仅支持 Windows 独立 Player；Editor 返回 false |
| `IsReady` / `Ready` | 本地网页导航完成；Python/Monaco 就绪仍应等待网页协议消息 |
| `Error` | 创建、加载、浏览器进程或消息队列的错误；空字符串表示未报告错误 |
| `SetRect(x, y, width, height)` | Player 客户区左上角为原点的物理像素矩形 |
| `SetVisible(bool)` | 控制原生子窗口可见性，不销毁页面 |
| `FocusPlayer()` | 在编辑区之外点击 Unity 控件时，把键盘焦点归还 Player；仅前台 Player 生效 |
| `PostJson(json)` | 网页在 `chrome.webview` 的 message 事件中以 `event.data` 对象接收 |
| `PollMessage()` | 返回网页发来的一个 JSON 字符串，无消息时返回 null |
| `Dispose()` | 请求在宿主 STA 上关闭控制器和子窗口，不等待 Unity UI 线程 |

网页到 Unity：

```javascript
chrome.webview.postMessage(JSON.stringify({type: "ready"}));
chrome.webview.addEventListener("message", event => {
    const command = event.data;
});
```

专用 STA 线程运行 Win32 消息循环，所有 WebView2 COM 操作和回调都在该线程执行。跨线程仅传递受锁保护的值，创建、布局、发送消息与关闭均不等待浏览器。每条消息最多 1 Mi UTF-16 字符，每个方向队列最多 256 条；教学控制器应按协议请求/响应，不连续堆积物理步消息。

本地导航和资源请求限制在初始 loopback 同源，外部弹窗、下载和权限申请被拒绝。页面仍需配置自己的 CSP；这个宿主不是任意不可信 Python 代码的系统级沙箱。原生窗口位于 Unity 图像上方，**打开设置、换肤或其他覆盖面板前必须调用 `SetVisible(false)`**。窗口矩形应随 Player 尺寸变化同步。

点击 Unity 画面不保证浏览器自动交回原生键盘焦点。主线程检测到编辑矩形外的指针按下时调用一次 `FocusPlayer()`，让滑块之后能接收 Home/End/方向键。该方法核对前台根窗口和本进程 HWND，同线程直接 `SetFocus`，只有脚本线程与 HWND 所属线程不同时才临时 `AttachThreadInput` 并立即解除；不调用 `SetForegroundWindow`，不应每帧强制调用。Win32 焦点 API 的效果仍需独立 Player 交互验证。

## 验证

```powershell
python .\Tools\WebViewHost\smoke_test.py
```

脚本使用隐藏 Win32 父窗口、真实 WebView2 和两个临时 loopback 服务；不打开 Unity、不操作桌面、不连接外部网址。检查结果写入忽略目录 `build/smoke-result.json`。当前 30 项通过，覆盖异步启动、正确父子窗口、预加载消息、中文和 100 KB JSON 往返、尺寸/DPI、拒绝不同源请求及导航、隐藏/恢复、非阻塞关闭及子窗口释放。

这项检查不替代 Unity Player 中的中文输入法、键盘焦点、Monaco/Pyodide 加载和设置遮挡验收。

实现依据：[微软线程模型](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/threading-model)、[Win32 WebView2 接口](https://learn.microsoft.com/en-us/microsoft-edge/webview2/reference/win32/icorewebview2)、[Runtime 分发说明](https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution)。
