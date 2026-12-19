using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace ControlLab.UnityPrototype
{
    /// <summary>
    /// Native Windows child-window browser. All methods are called on Unity's
    /// main thread; the DLL owns a separate STA and never invokes managed code.
    /// Load only the local lesson server, and hide this view before showing a
    /// Unity overlay because native child windows render above the Unity scene.
    /// </summary>
    public sealed class PidWebView : IDisposable
    {
        const string Library = "ControlLabWebView";
        const int MaximumMessageLength = 1024 * 1024;
        IntPtr handle, parentWindow;
        bool disposed;
        bool? lastVisible;
        int lastX = -1, lastY = -1, lastWidth = -1, lastHeight = -1;
        string error = "";
        StringBuilder buffer = new StringBuilder(4096);

        public bool IsSupported => Application.platform == RuntimePlatform.WindowsPlayer;
        public bool IsVisible => handle != IntPtr.Zero && lastVisible == true;
        public bool IsReady => handle != IntPtr.Zero && NativeState(handle) == 1;
        public bool Ready => IsReady;
        public string Error
        {
            get
            {
                if (handle == IntPtr.Zero) return error;
                string native = ReadText(false);
                return string.IsNullOrEmpty(native) ? error : native;
            }
        }

        /// <summary>Starts asynchronous loading. True means startup was accepted, not that Python is ready.</summary>
        public bool Initialize(string url, string userDataDirectory)
        {
            if (disposed) throw new ObjectDisposedException(nameof(PidWebView));
            if (handle != IntPtr.Zero) throw new InvalidOperationException("The editor browser has already been initialized.");
            if (!IsSupported)
            {
                error = "软件内 Python 编辑区目前需要 Windows 独立运行版，请构建后运行。";
                return false;
            }
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri address) || address.Scheme != "http"
                || !address.IsLoopback || !string.IsNullOrEmpty(address.UserInfo))
                throw new ArgumentException("The editor must use an HTTP loopback address.", nameof(url));
            if (string.IsNullOrWhiteSpace(userDataDirectory)) throw new ArgumentException("A browser data directory is required.", nameof(userDataDirectory));
            string directory = Path.GetFullPath(userDataDirectory);
            Directory.CreateDirectory(directory);
            parentWindow = FindPlayerWindow();
            if (parentWindow == IntPtr.Zero) { error = "未找到 ControlLab 的 Windows 窗口。"; return false; }
            try
            {
                handle = NativeCreate(parentWindow, url, directory);
                if (handle == IntPtr.Zero) error = "无法创建本地 Python 编辑区，请检查浏览器组件和本地地址。";
                return handle != IntPtr.Zero;
            }
            catch (DllNotFoundException) { error = "安装包缺少 Windows 浏览器组件 ControlLabWebView.dll。"; return false; }
            catch (EntryPointNotFoundException) { error = "Windows 浏览器组件版本不兼容。"; return false; }
            catch (BadImageFormatException) { error = "Windows 浏览器组件需要 64 位版本。"; return false; }
        }

        /// <summary>Physical pixels relative to the Player client area's top-left corner.</summary>
        public void SetRect(int x, int y, int width, int height)
        {
            if (handle == IntPtr.Zero) return;
            if (x < 0 || y < 0 || width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width));
            if (lastX == x && lastY == y && lastWidth == width && lastHeight == height) return;
            if (NativeSetRect(handle, x, y, width, height) != 0)
            {
                lastX = x; lastY = y; lastWidth = width; lastHeight = height;
            }
        }

        public void SetVisible(bool visible)
        {
            if (handle != IntPtr.Zero && lastVisible != visible && NativeSetVisible(handle, visible ? 1 : 0) != 0)
                lastVisible = visible;
        }

        /// <summary>
        /// Return keyboard focus after a click on Unity content outside the
        /// editor. This deliberately never activates a background application.
        /// Call once for that pointer-down, not continuously from Update.
        /// </summary>
        public void FocusPlayer()
        {
            if (disposed || parentWindow == IntPtr.Zero || !IsWindow(parentWindow)) return;
            const uint RootAncestor = 2;
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || GetAncestor(foreground, RootAncestor) != parentWindow) return;
            FocusOnOwnerThread(parentWindow);
        }

        static void FocusOnOwnerThread(IntPtr window)
        {
            uint owner = GetWindowThreadProcessId(window, out uint process);
            if (owner == 0 || process != GetCurrentProcessId()) return;
            uint caller = GetCurrentThreadId();
            if (owner == caller) { SetFocus(window); return; }
            // A Unity build may pump its HWND on a different thread from the
            // scripting Update. Attach only for this operation, and undo only
            // the explicit attachment that succeeded. SetFocus delivers the
            // real WM_KILLFOCUS/WM_SETFOCUS pair; synthetic key messages do not.
            if (!AttachThreadInput(caller, owner, true)) return;
            try { SetFocus(window); }
            finally { AttachThreadInput(caller, owner, false); }
        }

        /// <summary>JavaScript receives the parsed value at chrome.webview's message event, event.data.</summary>
        public void PostJson(string json)
        {
            if (handle == IntPtr.Zero) return;
            if (string.IsNullOrEmpty(json) || json.Length > MaximumMessageLength) throw new ArgumentException("Invalid editor message size.", nameof(json));
            if (NativePostJson(handle, json) == 0) error = "编辑区通信队列已满，请停止运行后重试。";
        }

        /// <summary>Returns one JSON string sent by chrome.webview.postMessage, or null.</summary>
        public string PollMessage() => handle == IntPtr.Zero ? null : ReadText(true);

        string ReadText(bool message)
        {
            buffer.Clear();
            int needed = message ? NativePollMessage(handle, buffer, buffer.Capacity) : NativeGetError(handle, buffer, buffer.Capacity);
            if (needed == 0) return null;
            if (needed > MaximumMessageLength + 1) { error = "编辑区消息超出大小限制。"; return null; }
            if (needed > buffer.Capacity)
            {
                buffer = new StringBuilder(needed);
                if (message) NativePollMessage(handle, buffer, buffer.Capacity);
                else NativeGetError(handle, buffer, buffer.Capacity);
            }
            return buffer.ToString();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            parentWindow = IntPtr.Zero;
            if (handle == IntPtr.Zero) return;
            IntPtr closing = handle;
            handle = IntPtr.Zero;
            NativeDestroy(closing);
        }

        static IntPtr FindPlayerWindow()
        {
            uint process = GetCurrentProcessId();
            IntPtr result = IntPtr.Zero;
            EnumWindows((window, _) =>
            {
                GetWindowThreadProcessId(window, out uint owner);
                if (owner != process || !IsWindowVisible(window)) return true;
                var name = new StringBuilder(128);
                GetClassName(window, name, name.Capacity);
                if (name.ToString() != "UnityWndClass") return true;
                result = window;
                return false;
            }, IntPtr.Zero);
            return result;
        }

        delegate bool EnumWindowCallback(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowCallback callback, IntPtr data);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr window, uint flags);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetFocus(IntPtr window);
        [DllImport("user32.dll", SetLastError = true)] static extern bool AttachThreadInput(uint caller, uint owner, bool attach);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int maximum);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport(Library, EntryPoint = "CWV_Create", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] static extern IntPtr NativeCreate(IntPtr parent, string url, string userDataDirectory);
        [DllImport(Library, EntryPoint = "CWV_SetRect", CallingConvention = CallingConvention.Cdecl)] static extern int NativeSetRect(IntPtr view, int x, int y, int width, int height);
        [DllImport(Library, EntryPoint = "CWV_SetVisible", CallingConvention = CallingConvention.Cdecl)] static extern int NativeSetVisible(IntPtr view, int visible);
        [DllImport(Library, EntryPoint = "CWV_PostJson", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] static extern int NativePostJson(IntPtr view, string json);
        [DllImport(Library, EntryPoint = "CWV_PollMessage", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] static extern int NativePollMessage(IntPtr view, StringBuilder buffer, int capacity);
        [DllImport(Library, EntryPoint = "CWV_GetError", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Unicode)] static extern int NativeGetError(IntPtr view, StringBuilder buffer, int capacity);
        [DllImport(Library, EntryPoint = "CWV_GetState", CallingConvention = CallingConvention.Cdecl)] static extern int NativeState(IntPtr view);
        [DllImport(Library, EntryPoint = "CWV_Destroy", CallingConvention = CallingConvention.Cdecl)] static extern void NativeDestroy(IntPtr view);
    }
}
