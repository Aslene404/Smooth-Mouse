const HOST = 'com.redfinder.native';
let nativePort = null;
let lastStatus = { state: 'disconnected', message: 'Native helper is not connected.' };
const popupPorts = new Set();

function broadcast(message) {
  lastStatus = message;
  for (const port of popupPorts) {
    try { port.postMessage({ type: 'native-status', ...message }); } catch (_) {}
  }
}

function connectNative() {
  if (nativePort) return nativePort;
  try {
    nativePort = chrome.runtime.connectNative(HOST);
    nativePort.onMessage.addListener(message => broadcast(message));
    nativePort.onDisconnect.addListener(() => {
      const error = chrome.runtime.lastError?.message;
      nativePort = null;
      broadcast({ state: 'disconnected', message: error || 'Native helper disconnected.' });
    });
    return nativePort;
  } catch (error) {
    broadcast({ state: 'error', message: error.message || 'Could not connect to the Windows helper.' });
    return null;
  }
}

chrome.runtime.onConnect.addListener(port => {
  if (port.name !== 'redfinder-popup') return;
  popupPorts.add(port);
  port.postMessage({ type: 'native-status', ...lastStatus });
  port.onMessage.addListener(message => {
    const native = connectNative();
    if (!native) return;
    try { native.postMessage(message); }
    catch (error) { broadcast({ state: 'error', message: error.message }); }
  });
  port.onDisconnect.addListener(() => popupPorts.delete(port));
});
