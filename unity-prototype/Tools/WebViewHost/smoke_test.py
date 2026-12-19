"""Exercise the real native WebView2 bridge in a hidden Win32 window.

No Unity Editor, desktop input, screenshots, or external network are used.
Python standard library only. Run after Build-WebViewHost.ps1.
"""
from __future__ import annotations

import ctypes as C
from ctypes import wintypes as W
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
from pathlib import Path
import tempfile
import threading
import time

ROOT = Path(__file__).resolve().parent
user32 = C.WinDLL("user32", use_last_error=True)
kernel32 = C.WinDLL("kernel32", use_last_error=True)
user32.CreateWindowExW.argtypes = [W.DWORD, W.LPCWSTR, W.LPCWSTR, W.DWORD, C.c_int, C.c_int, C.c_int, C.c_int,
                                  W.HWND, W.HMENU, W.HINSTANCE, W.LPVOID]
user32.CreateWindowExW.restype = W.HWND
user32.DestroyWindow.argtypes = [W.HWND]
user32.PeekMessageW.argtypes = [C.POINTER(W.MSG), W.HWND, W.UINT, W.UINT, W.UINT]
user32.TranslateMessage.argtypes = [C.POINTER(W.MSG)]
user32.DispatchMessageW.argtypes = [C.POINTER(W.MSG)]
user32.DispatchMessageW.restype = C.c_ssize_t
user32.FindWindowExW.argtypes = [W.HWND, W.HWND, W.LPCWSTR, W.LPCWSTR]
user32.FindWindowExW.restype = W.HWND
kernel32.GetModuleHandleW.argtypes = [W.LPCWSTR]
kernel32.GetModuleHandleW.restype = W.HINSTANCE

dll = C.CDLL(str(ROOT / "build/x64/Release/ControlLabWebView.dll"))
dll.CWV_Create.argtypes = [W.HWND, W.LPCWSTR, W.LPCWSTR]
dll.CWV_Create.restype = C.c_void_p
dll.CWV_SetRect.argtypes = [C.c_void_p, C.c_int, C.c_int, C.c_int, C.c_int]
dll.CWV_SetVisible.argtypes = [C.c_void_p, C.c_int]
dll.CWV_PostJson.argtypes = [C.c_void_p, W.LPCWSTR]
dll.CWV_PollMessage.argtypes = [C.c_void_p, W.LPWSTR, C.c_int]
dll.CWV_GetError.argtypes = [C.c_void_p, W.LPWSTR, C.c_int]
dll.CWV_GetState.argtypes = [C.c_void_p]
dll.CWV_Destroy.argtypes = [C.c_void_p]
dll.CWV_Destroy.restype = None

checks: list[str] = []
other_requests: list[str] = []
messages: list[dict] = []

def check(condition: bool, name: str):
    if not condition:
        raise AssertionError(name)
    checks.append(name)

class OtherHandler(BaseHTTPRequestHandler):
    def do_GET(self):
        other_requests.append(self.path)
        self.send_response(200)
        self.end_headers()
        self.wfile.write(b"foreign origin")
    def log_message(self, *_):
        pass

other = ThreadingHTTPServer(("127.0.0.1", 0), OtherHandler)
other_url = f"http://127.0.0.1:{other.server_port}"
page = ("""<!doctype html><meta charset="utf-8"><textarea autofocus>Python 编辑器测试</textarea><script>
const send = x => chrome.webview.postMessage(JSON.stringify(x));
chrome.webview.addEventListener('message', async event => {
  const data = event.data;
  if (data.op === 'echo') send({type:'echo', payload:data.payload});
  if (data.op === 'dimensions') send({type:'dimensions', width:innerWidth,height:innerHeight,dpr:devicePixelRatio});
  if (data.op === 'foreign-fetch') {
    try { const r=await fetch(OTHER+'/resource'); send({type:'foreign-fetch',status:r.status}); }
    catch(e) { send({type:'foreign-fetch',blocked:true}); }
  }
  if (data.op === 'foreign-navigation') {
    location.href=OTHER+'/navigation';
    setTimeout(()=>send({type:'survived-navigation'}), 300);
  }
});
send({type:'ready', unicode:'倒立摆 · PID'});
</script>""").replace("OTHER", json.dumps(other_url))

class Handler(BaseHTTPRequestHandler):
    def do_GET(self):
        payload = page.encode("utf-8")
        self.send_response(200)
        self.send_header("Content-Type", "text/html; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        self.wfile.write(payload)
    def log_message(self, *_):
        pass

server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
for service in (server, other):
    threading.Thread(target=service.serve_forever, daemon=True).start()
url = f"http://127.0.0.1:{server.server_port}/"
userdata = Path(tempfile.mkdtemp(prefix="smoke-profile-", dir=ROOT / "build"))
host = user32.CreateWindowExW(0, "STATIC", "ControlLab hidden WebView smoke", 0x00CF0000,
                             0, 0, 1000, 700, None, None, kernel32.GetModuleHandleW(None), None)
check(bool(host), "hidden parent HWND created")
view = None

def pump():
    msg = W.MSG()
    while user32.PeekMessageW(C.byref(msg), None, 0, 0, 1):
        user32.TranslateMessage(C.byref(msg))
        user32.DispatchMessageW(C.byref(msg))
    if view:
        while True:
            required = dll.CWV_PollMessage(view, None, 0)
            if not required:
                break
            value = C.create_unicode_buffer(required)
            dll.CWV_PollMessage(view, value, required)
            messages.append(json.loads(value.value))

def until(predicate, seconds=15):
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        pump()
        if predicate():
            return True
        time.sleep(0.01)
    if view:
        error = C.create_unicode_buffer(4096)
        dll.CWV_GetError(view, error, len(error))
        print("native error:", error.value)
    return False

def post(data):
    check(dll.CWV_PostJson(view, json.dumps(data, ensure_ascii=False)) == 1, f"accepted {data['op']} message")

try:
    for denied in ("https://example.com/", "http://localhost.example.com/", "http://localhost@127.0.0.1/"):
        check(not dll.CWV_Create(host, denied, str(userdata)), "reject non-local/credential origin " + denied)
    start = time.monotonic()
    view = dll.CWV_Create(host, url, str(userdata))
    elapsed = time.monotonic() - start
    check(bool(view), "native asynchronous initialization accepted")
    check(elapsed < 0.5, "initialization returns without waiting for browser")
    check(dll.CWV_SetRect(view, 320, 80, 600, 450) == 1, "client rectangle accepted")
    check(dll.CWV_SetRect(view, -1, 0, 600, 450) == 0, "negative rectangle rejected")
    check(dll.CWV_SetVisible(view, 1) == 1, "visibility command accepted while parent stays hidden")
    post({"op": "echo", "payload": "queued-before-ready"})
    check(until(lambda: dll.CWV_GetState(view) == 1 and any(m.get("payload") == "queued-before-ready" for m in messages)), "page loaded and pre-ready message delivered")
    check(any(m.get("unicode") == "倒立摆 · PID" for m in messages), "JavaScript to native Unicode JSON received")
    check(bool(user32.FindWindowExW(host, None, "ControlLab.PidWebView.Host", None)), "browser is a child of the supplied parent")
    text = "# 中文 PID\n" + "1234567890" * 10000
    post({"op": "echo", "payload": text})
    check(until(lambda: any(m.get("payload") == text for m in messages)), "100 KB code-sized Unicode JSON round trip")
    post({"op": "dimensions"})
    check(until(lambda: any(m.get("type") == "dimensions" for m in messages)), "web dimensions received")
    dimensions = next(m for m in messages if m.get("type") == "dimensions")
    check(abs(dimensions["width"] * dimensions["dpr"] - 600) <= 2 and abs(dimensions["height"] * dimensions["dpr"] - 450) <= 2,
          "native client bounds and browser pixel dimensions agree")
    check(dll.CWV_SetRect(view, 350, 100, 500, 400) == 1, "resize accepted")
    time.sleep(0.1)
    post({"op": "foreign-fetch"})
    check(until(lambda: any(m.get("type") == "foreign-fetch" for m in messages)), "different-origin request completed as blocked")
    check(not other_requests, "different loopback origin received no resource request")
    post({"op": "foreign-navigation"})
    check(until(lambda: any(m.get("type") == "survived-navigation" for m in messages)), "blocked navigation preserves current editor")
    check(not other_requests, "different loopback origin received no navigation")
    check(dll.CWV_GetState(view) == 1, "blocked external navigation does not fail ready state")
    check(dll.CWV_SetVisible(view, 0) == 1, "hide accepted")
    check(dll.CWV_SetVisible(view, 1) == 1, "show again accepted")
    start = time.monotonic()
    dll.CWV_Destroy(view)
    view = None
    check(time.monotonic() - start < 0.5, "dispose returns without blocking parent UI")
    check(until(lambda: not user32.FindWindowExW(host, None, "ControlLab.PidWebView.Host", None)), "dispose removes native child window")
    result = {"passed": len(checks), "checks": checks, "initializeSeconds": elapsed,
              "scope": "hidden native Win32/WebView2 bridge; not Unity GUI or IME QA"}
    (ROOT / "build/smoke-result.json").write_text(json.dumps(result, indent=2, ensure_ascii=False), encoding="utf-8")
    print(json.dumps(result, indent=2, ensure_ascii=False))
finally:
    if view:
        dll.CWV_Destroy(view)
        view = None
        until(lambda: not user32.FindWindowExW(host, None, "ControlLab.PidWebView.Host", None), 5)
    user32.DestroyWindow(host)
    server.shutdown()
    other.shutdown()
