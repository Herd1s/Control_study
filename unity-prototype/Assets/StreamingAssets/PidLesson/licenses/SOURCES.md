# Third-party sources

The shipped browser runtime is self-contained. No CDN is used at runtime.

| Component | Fixed version | Upstream source | License |
| --- | --- | --- | --- |
| Monaco Editor | 0.57.0 | https://github.com/microsoft/monaco-editor/tree/v0.57.0 | MIT; bundled ThirdPartyNotices.txt |
| DOMPurify (Monaco dependency) | 3.4.15 | https://github.com/cure53/DOMPurify/tree/3.4.15 | Apache-2.0 OR MPL-2.0; both notices included |
| Marked (Monaco dependency) | 14.0.0 | https://github.com/markedjs/marked/tree/v14.0.0 | MIT |
| Pyodide | 314.0.8 | https://github.com/pyodide/pyodide/tree/314.0.8 | MPL-2.0; source available at this exact tag |
| CPython | 3.14.2 | https://github.com/python/cpython/tree/v3.14.2 | PSF License Agreement and included historical notices |
| Vite (build tool only) | 8.3.8 | https://github.com/vitejs/vite/tree/v8.3.8 | MIT |

The Pyodide runtime files are copied byte-for-byte from the fixed npm package;
the main application does not modify their source. `asset-manifest.json` records
SHA-256 hashes of all packaged files. Python's standard library and the runtime
include upstream code with additional notices: consult the linked Pyodide source
and the CPython license shipped here. The npm lock file records package integrity.
