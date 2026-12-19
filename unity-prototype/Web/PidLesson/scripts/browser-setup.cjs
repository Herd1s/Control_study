async (page) => {
  // A browser-only stand-in for native WebView2. It records the public bridge;
  // it exposes no editor internals or controller/model shortcuts.
  await page.addInitScript(() => {
    const listeners = [];
    window.__hostMessages = [];
    window.__sendHost = (message) => listeners.forEach((listener) => listener({ data: JSON.stringify(message) }));
    window.chrome ??= {};
    window.chrome.webview = {
      addEventListener: (name, listener) => { if (name === 'message') listeners.push(listener); },
      postMessage: (raw) => window.__hostMessages.push(JSON.parse(raw)),
    };
  });
  await page.route('**/*', async (route) => {
    const url = new URL(route.request().url());
    if (url.hostname !== '127.0.0.1') return route.abort('blockedbyclient');
    return route.continue();
  });
  console.log('Native bridge stand-in installed; non-loopback requests blocked.');
}
