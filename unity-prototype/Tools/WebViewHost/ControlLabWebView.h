#pragma once
#include <windows.h>

#ifdef CONTROLLAB_WEBVIEW_EXPORTS
#define CWV_API extern "C" __declspec(dllexport)
#else
#define CWV_API extern "C" __declspec(dllimport)
#endif

// All entry points are non-blocking. COM and HWND work stays on the host STA.
CWV_API void* __cdecl CWV_Create(HWND parent, const wchar_t* url, const wchar_t* userDataDirectory);
CWV_API int __cdecl CWV_SetRect(void* handle, int x, int y, int width, int height);
CWV_API int __cdecl CWV_SetVisible(void* handle, int visible);
CWV_API int __cdecl CWV_PostJson(void* handle, const wchar_t* json);
// Returns UTF-16 capacity including NUL, or zero if empty. An undersized buffer
// does not consume a message. Calls for the same handle must be serialized.
CWV_API int __cdecl CWV_PollMessage(void* handle, wchar_t* buffer, int capacity);
CWV_API int __cdecl CWV_GetError(void* handle, wchar_t* buffer, int capacity);
CWV_API int __cdecl CWV_GetState(void* handle); // 0 loading, 1 ready, -1 failed, 2 closing
CWV_API void __cdecl CWV_Destroy(void* handle);
