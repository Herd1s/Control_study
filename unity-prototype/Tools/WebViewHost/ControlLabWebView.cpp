#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#define CONTROLLAB_WEBVIEW_EXPORTS
#include "ControlLabWebView.h"
#include <ole2.h>
#include <wrl.h>
#include <WebView2.h>
#include <cwctype>
#include <winhttp.h>
#include <algorithm>
#include <atomic>
#include <deque>
#include <memory>
#include <mutex>
#include <string>
#include <thread>

using Microsoft::WRL::ComPtr;
using Microsoft::WRL::Callback;

namespace {
constexpr UINT Pulse = WM_APP + 41;
constexpr size_t MaxMessage = 1024 * 1024;
constexpr size_t MaxPending = 256;
constexpr wchar_t WindowClass[] = L"ControlLab.PidWebView.Host";

// Canonical origin comparison avoids prefix matching such as localhost.evil.
std::wstring LocalOrigin(const std::wstring& url) {
    URL_COMPONENTS parts{};
    parts.dwStructSize = sizeof(parts);
    parts.dwHostNameLength = parts.dwUserNameLength = parts.dwPasswordLength = static_cast<DWORD>(-1);
    if (!WinHttpCrackUrl(url.c_str(), static_cast<DWORD>(url.size()), 0, &parts)
        || parts.nScheme != INTERNET_SCHEME_HTTP || parts.dwUserNameLength || parts.dwPasswordLength) return {};
    std::wstring host(parts.lpszHostName, parts.dwHostNameLength);
    std::transform(host.begin(), host.end(), host.begin(), [](wchar_t ch) { return static_cast<wchar_t>(towlower(ch)); });
    if (host != L"127.0.0.1" && host != L"localhost" && host != L"[::1]" && host != L"::1") return {};
    return L"http://" + host + L":" + std::to_wstring(parts.nPort);
}

struct State : std::enable_shared_from_this<State> {
    HWND parent{}, host{};
    std::wstring url, origin, userDataDirectory;
    std::mutex mutex;
    RECT desired{0, 0, 1, 1};
    RECT applied{-1, -1, -1, -1};
    bool visible = false, appliedVisible = false;
    std::wstring error;
    std::deque<std::wstring> incoming, outgoing;
    std::atomic<int> status{0};
    std::atomic<DWORD> threadId{0};
    std::atomic<bool> closing{false};
    ComPtr<ICoreWebView2Environment> environment;
    ComPtr<ICoreWebView2Controller> controller;
    ComPtr<ICoreWebView2> web;
    EventRegistrationToken navigation{}, completed{}, messages{}, newWindow{}, permissions{}, resources{}, processFailed{}, downloads{};
    ComPtr<ICoreWebView2_4> web4;

    void Wake() { DWORD id = threadId.load(); if (id) PostThreadMessageW(id, Pulse, 0, 0); }
    void Fail(const wchar_t* operation, HRESULT result) {
        wchar_t suffix[32]{};
        swprintf_s(suffix, L" (0x%08X)", static_cast<unsigned>(result));
        { std::lock_guard<std::mutex> guard(mutex); error = std::wstring(operation) + suffix; }
        status = -1;
    }
    bool SameOrigin(const wchar_t* uri) const { return uri && LocalOrigin(uri) == origin; }
    bool ResourceAllowed(const wchar_t* uri) const {
        if (!uri) return false;
        std::wstring value(uri);
        if (value.rfind(L"data:", 0) == 0) return true;
        if (value.rfind(L"blob:", 0) == 0) value.erase(0, 5);
        return SameOrigin(value.c_str());
    }
    void Receive(std::wstring value) {
        if (value.size() > MaxMessage) return;
        std::lock_guard<std::mutex> guard(mutex);
        // Do not silently discard a controller result when the consumer stalls.
        if (incoming.size() >= MaxPending) { error = L"WebView message queue overflow."; status = -1; return; }
        incoming.push_back(std::move(value));
    }
    void Apply() {
        if (!host || closing) return;
        RECT rect;
        bool show;
        std::deque<std::wstring> send;
        {
            std::lock_guard<std::mutex> guard(mutex);
            rect = desired;
            show = visible;
            if (status == 1) send.swap(outgoing);
        }
        if (!EqualRect(&rect, &applied)) {
            SetWindowPos(host, nullptr, rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top,
                SWP_NOZORDER | SWP_NOACTIVATE);
            applied = rect;
            if (controller) {
                RECT local{0, 0, rect.right - rect.left, rect.bottom - rect.top};
                controller->put_Bounds(local);
                controller->NotifyParentWindowPositionChanged();
            }
        }
        if (show != appliedVisible) {
            ShowWindow(host, show ? SW_SHOWNOACTIVATE : SW_HIDE);
            appliedVisible = show;
        }
        if (controller) controller->put_IsVisible(show ? TRUE : FALSE);
        if (web) for (const auto& json : send) {
            HRESULT hr = web->PostWebMessageAsJson(json.c_str());
            if (FAILED(hr)) { Fail(L"Sending a message to the Python editor failed", hr); break; }
        }
    }
    HRESULT Configure() {
        auto self = shared_from_this();
        ComPtr<ICoreWebView2Settings> settings;
        HRESULT hr = web->get_Settings(&settings);
        if (FAILED(hr)) return hr;
        settings->put_IsScriptEnabled(TRUE);
        settings->put_IsWebMessageEnabled(TRUE);
        settings->put_AreDefaultScriptDialogsEnabled(FALSE);
        settings->put_AreDefaultContextMenusEnabled(FALSE);
        settings->put_AreDevToolsEnabled(FALSE);
        settings->put_IsStatusBarEnabled(FALSE);
        ComPtr<ICoreWebView2Settings3> settings3;
        if (SUCCEEDED(settings.As(&settings3))) settings3->put_AreBrowserAcceleratorKeysEnabled(FALSE);
        // These handlers run only on this STA. Never call Unity from a callback.
        hr = web->add_NavigationStarting(Callback<ICoreWebView2NavigationStartingEventHandler>(
            [self](ICoreWebView2*, ICoreWebView2NavigationStartingEventArgs* args) -> HRESULT {
                LPWSTR uri = nullptr;
                args->get_Uri(&uri);
                bool allowed = self->SameOrigin(uri);
                CoTaskMemFree(uri);
                if (!allowed) args->put_Cancel(TRUE);
                return S_OK;
            }).Get(), &navigation);
        if (FAILED(hr)) return hr;
        hr = web->add_NavigationCompleted(Callback<ICoreWebView2NavigationCompletedEventHandler>(
            [self](ICoreWebView2*, ICoreWebView2NavigationCompletedEventArgs* args) -> HRESULT {
                if (self->closing) return S_OK;
                BOOL success = FALSE;
                args->get_IsSuccess(&success);
                if (success) { self->status = 1; self->Apply(); }
                else {
                    COREWEBVIEW2_WEB_ERROR_STATUS reason;
                    args->get_WebErrorStatus(&reason);
                    // A deliberately blocked external link does not kill the existing page.
                    if (self->status != 1) self->Fail(L"Loading the local Python editor failed", HRESULT_FROM_WIN32(reason));
                }
                return S_OK;
            }).Get(), &completed);
        if (FAILED(hr)) return hr;
        hr = web->add_WebMessageReceived(Callback<ICoreWebView2WebMessageReceivedEventHandler>(
            [self](ICoreWebView2*, ICoreWebView2WebMessageReceivedEventArgs* args) -> HRESULT {
                LPWSTR source = nullptr;
                args->get_Source(&source);
                bool allowed = self->SameOrigin(source);
                CoTaskMemFree(source);
                if (!allowed || self->closing) return S_OK;
                LPWSTR value = nullptr;
                HRESULT result = args->TryGetWebMessageAsString(&value);
                if (FAILED(result)) result = args->get_WebMessageAsJson(&value);
                if (SUCCEEDED(result) && value) self->Receive(value);
                CoTaskMemFree(value);
                return S_OK;
            }).Get(), &messages);
        if (FAILED(hr)) return hr;
        hr = web->add_NewWindowRequested(Callback<ICoreWebView2NewWindowRequestedEventHandler>(
            [](ICoreWebView2*, ICoreWebView2NewWindowRequestedEventArgs* args) -> HRESULT {
                args->put_Handled(TRUE); return S_OK;
            }).Get(), &newWindow);
        if (FAILED(hr)) return hr;
        hr = web->add_PermissionRequested(Callback<ICoreWebView2PermissionRequestedEventHandler>(
            [](ICoreWebView2*, ICoreWebView2PermissionRequestedEventArgs* args) -> HRESULT {
                args->put_State(COREWEBVIEW2_PERMISSION_STATE_DENY); return S_OK;
            }).Get(), &permissions);
        if (FAILED(hr)) return hr;
        hr = web->AddWebResourceRequestedFilter(L"*", COREWEBVIEW2_WEB_RESOURCE_CONTEXT_ALL);
        if (FAILED(hr)) return hr;
        hr = web->add_WebResourceRequested(Callback<ICoreWebView2WebResourceRequestedEventHandler>(
            [self](ICoreWebView2*, ICoreWebView2WebResourceRequestedEventArgs* args) -> HRESULT {
                ComPtr<ICoreWebView2WebResourceRequest> request;
                if (FAILED(args->get_Request(&request))) return S_OK;
                LPWSTR uri = nullptr;
                request->get_Uri(&uri);
                bool allowed = self->ResourceAllowed(uri);
                CoTaskMemFree(uri);
                if (!allowed) {
                    ComPtr<ICoreWebView2WebResourceResponse> response;
                    self->environment->CreateWebResourceResponse(nullptr, 403, L"Local resources only", L"Content-Length: 0", &response);
                    args->put_Response(response.Get());
                }
                return S_OK;
            }).Get(), &resources);
        if (FAILED(hr)) return hr;
        hr = web->add_ProcessFailed(Callback<ICoreWebView2ProcessFailedEventHandler>(
            [self](ICoreWebView2*, ICoreWebView2ProcessFailedEventArgs* args) -> HRESULT {
                if (self->closing) return S_OK;
                COREWEBVIEW2_PROCESS_FAILED_KIND kind{};
                // WebView2 restarts its GPU process. Keep the page, worker and unsaved edits alive.
                if (args && SUCCEEDED(args->get_ProcessFailedKind(&kind)) &&
                    kind == COREWEBVIEW2_PROCESS_FAILED_KIND_GPU_PROCESS_EXITED) return S_OK;
                self->Fail(L"The Python editor browser process stopped", E_FAIL);
                return S_OK;
            }).Get(), &processFailed);
        if (FAILED(hr)) return hr;
        if (SUCCEEDED(web.As(&web4))) {
            hr = web4->add_DownloadStarting(Callback<ICoreWebView2DownloadStartingEventHandler>(
                [](ICoreWebView2*, ICoreWebView2DownloadStartingEventArgs* args) -> HRESULT {
                    args->put_Cancel(TRUE); args->put_Handled(TRUE); return S_OK;
                }).Get(), &downloads);
        }
        return hr;
    }
    void Close() {
        if (web) {
            web->remove_NavigationStarting(navigation);
            web->remove_NavigationCompleted(completed);
            web->remove_WebMessageReceived(messages);
            web->remove_NewWindowRequested(newWindow);
            web->remove_PermissionRequested(permissions);
            web->remove_WebResourceRequested(resources);
            web->remove_ProcessFailed(processFailed);
        }
        if (web4) { web4->remove_DownloadStarting(downloads); web4.Reset(); }
        if (controller) controller->Close();
        web.Reset(); controller.Reset(); environment.Reset();
        if (host && IsWindow(host)) DestroyWindow(host);
        host = nullptr;
    }
};

LRESULT CALLBACK WindowProc(HWND hwnd, UINT msg, WPARAM wparam, LPARAM lparam) {
    State* state = reinterpret_cast<State*>(GetWindowLongPtrW(hwnd, GWLP_USERDATA));
    if (msg == WM_NCCREATE) {
        state = static_cast<State*>(reinterpret_cast<CREATESTRUCTW*>(lparam)->lpCreateParams);
        SetWindowLongPtrW(hwnd, GWLP_USERDATA, reinterpret_cast<LONG_PTR>(state));
    }
    if (msg == WM_SETFOCUS && state && state->controller)
        state->controller->MoveFocus(COREWEBVIEW2_MOVE_FOCUS_REASON_PROGRAMMATIC);
    if (msg == WM_ERASEBKGND) return 1;
    if (msg == WM_DESTROY) PostQuitMessage(0);
    return DefWindowProcW(hwnd, msg, wparam, lparam);
}

void Run(const std::shared_ptr<State>& self) {
    HRESULT hr = CoInitializeEx(nullptr, COINIT_APARTMENTTHREADED);
    if (FAILED(hr)) { self->Fail(L"Initializing the browser UI thread failed", hr); return; }
    // Keep child and parent in the same DPI context. Bounds are physical pixels.
    auto getContext = reinterpret_cast<DPI_AWARENESS_CONTEXT(WINAPI*)(HWND)>(GetProcAddress(GetModuleHandleW(L"user32.dll"), "GetWindowDpiAwarenessContext"));
    auto setContext = reinterpret_cast<DPI_AWARENESS_CONTEXT(WINAPI*)(DPI_AWARENESS_CONTEXT)>(GetProcAddress(GetModuleHandleW(L"user32.dll"), "SetThreadDpiAwarenessContext"));
    if (getContext && setContext) setContext(getContext(self->parent));
    MSG message{};
    PeekMessageW(&message, nullptr, WM_USER, WM_USER, PM_NOREMOVE);
    self->threadId = GetCurrentThreadId();
    WNDCLASSEXW wc{sizeof(WNDCLASSEXW)};
    wc.hInstance = GetModuleHandleW(nullptr);
    wc.lpfnWndProc = WindowProc;
    wc.lpszClassName = WindowClass;
    wc.hCursor = LoadCursorW(nullptr, IDC_ARROW);
    if (!RegisterClassExW(&wc) && GetLastError() != ERROR_CLASS_ALREADY_EXISTS)
        self->Fail(L"Registering the editor window failed", HRESULT_FROM_WIN32(GetLastError()));
    else if (!self->closing) {
        self->host = CreateWindowExW(0, WindowClass, L"Python editor", WS_CHILD | WS_CLIPSIBLINGS | WS_CLIPCHILDREN,
            0, 0, 1, 1, self->parent, nullptr, wc.hInstance, self.get());
        if (!self->host) self->Fail(L"Creating the editor window failed", HRESULT_FROM_WIN32(GetLastError()));
    }
    LPWSTR runtimeVersion = nullptr;
    hr = GetAvailableCoreWebView2BrowserVersionString(nullptr, &runtimeVersion);
    CoTaskMemFree(runtimeVersion);
    if (FAILED(hr)) self->Fail(L"Microsoft Edge WebView2 Runtime is not installed", hr);
    if (self->host && self->status != -1 && !self->closing) {
        hr = CreateCoreWebView2EnvironmentWithOptions(nullptr, self->userDataDirectory.c_str(), nullptr,
            Callback<ICoreWebView2CreateCoreWebView2EnvironmentCompletedHandler>(
            [self](HRESULT result, ICoreWebView2Environment* environment) -> HRESULT {
                if (self->closing) return S_OK;
                if (FAILED(result) || !environment) { self->Fail(L"Creating the browser environment failed", result); return S_OK; }
                self->environment = environment;
                HRESULT create = environment->CreateCoreWebView2Controller(self->host,
                    Callback<ICoreWebView2CreateCoreWebView2ControllerCompletedHandler>(
                    [self](HRESULT result, ICoreWebView2Controller* controller) -> HRESULT {
                        if (self->closing) { if (controller) controller->Close(); return S_OK; }
                        if (FAILED(result) || !controller) { self->Fail(L"Creating the browser controller failed", result); return S_OK; }
                        self->controller = controller;
                        HRESULT configured = controller->get_CoreWebView2(&self->web);
                        if (SUCCEEDED(configured)) configured = self->Configure();
                        if (FAILED(configured)) { self->Fail(L"Configuring the local Python editor failed", configured); return S_OK; }
                        self->applied = {-1, -1, -1, -1};
                        self->Apply();
                        HRESULT navigate = self->web->Navigate(self->url.c_str());
                        if (FAILED(navigate)) self->Fail(L"Opening the local Python editor failed", navigate);
                        return S_OK;
                    }).Get());
                if (FAILED(create)) self->Fail(L"Starting the browser controller failed", create);
                return S_OK;
            }).Get());
        if (FAILED(hr)) self->Fail(L"Starting WebView2 failed", hr);
    }
    self->Apply();
    while (!self->closing && GetMessageW(&message, nullptr, 0, 0) > 0) {
        if (message.message == Pulse && !message.hwnd) self->Apply();
        else { TranslateMessage(&message); DispatchMessageW(&message); }
    }
    self->closing = true;
    self->status = 2;
    self->Close();
    self->threadId = 0;
    CoUninitialize();
}

struct Handle { std::shared_ptr<State> state; };
std::shared_ptr<State> Get(void* handle) { return handle ? static_cast<Handle*>(handle)->state : nullptr; }
int Copy(const std::wstring& value, wchar_t* buffer, int capacity) {
    int needed = static_cast<int>(value.size()) + 1;
    if (buffer && capacity >= needed) memcpy(buffer, value.c_str(), needed * sizeof(wchar_t));
    return needed;
}
}

void* __cdecl CWV_Create(HWND parent, const wchar_t* url, const wchar_t* userDataDirectory) {
    DWORD process = 0;
    GetWindowThreadProcessId(parent, &process);
    if (!IsWindow(parent) || process != GetCurrentProcessId() || !url || !userDataDirectory || !*userDataDirectory) return nullptr;
    std::wstring origin = LocalOrigin(url);
    if (origin.empty()) return nullptr;
    try {
        auto state = std::make_shared<State>();
        state->parent = parent; state->url = url; state->origin = origin; state->userDataDirectory = userDataDirectory;
        auto handle = std::make_unique<Handle>();
        handle->state = state;
        std::thread([state] { Run(state); }).detach();
        return handle.release();
    } catch (...) { return nullptr; }
}

int __cdecl CWV_SetRect(void* handle, int x, int y, int width, int height) {
    auto state = Get(handle);
    if (!state || state->closing || width < 1 || height < 1 || x < 0 || y < 0 || width > 32768 || height > 32768) return 0;
    { std::lock_guard<std::mutex> guard(state->mutex); state->desired = {x, y, x + width, y + height}; }
    state->Wake(); return 1;
}
int __cdecl CWV_SetVisible(void* handle, int visible) {
    auto state = Get(handle);
    if (!state || state->closing) return 0;
    { std::lock_guard<std::mutex> guard(state->mutex); state->visible = visible != 0; }
    state->Wake(); return 1;
}
int __cdecl CWV_PostJson(void* handle, const wchar_t* json) {
    auto state = Get(handle);
    if (!state || state->closing || !json || wcsnlen_s(json, MaxMessage + 1) > MaxMessage) return 0;
    { std::lock_guard<std::mutex> guard(state->mutex);
      if (state->outgoing.size() >= MaxPending) return 0;
      state->outgoing.emplace_back(json); }
    state->Wake(); return 1;
}
int __cdecl CWV_PollMessage(void* handle, wchar_t* buffer, int capacity) {
    auto state = Get(handle);
    if (!state) return 0;
    std::lock_guard<std::mutex> guard(state->mutex);
    if (state->incoming.empty()) return 0;
    int needed = Copy(state->incoming.front(), buffer, capacity);
    if (buffer && capacity >= needed) state->incoming.pop_front();
    return needed;
}
int __cdecl CWV_GetError(void* handle, wchar_t* buffer, int capacity) {
    auto state = Get(handle);
    if (!state) return 0;
    std::lock_guard<std::mutex> guard(state->mutex);
    return state->error.empty() ? 0 : Copy(state->error, buffer, capacity);
}
int __cdecl CWV_GetState(void* handle) { auto state = Get(handle); return state ? state->status.load() : 2; }
void __cdecl CWV_Destroy(void* handle) {
    if (!handle) return;
    auto state = Get(handle);
    state->closing = true;
    state->Wake();
    delete static_cast<Handle*>(handle);
    // Never wait for the STA here: cross-thread child-window destruction can
    // synchronously message Unity's UI thread. The worker owns its own lifetime.
}
