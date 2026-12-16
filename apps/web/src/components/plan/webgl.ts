let cached: boolean | null = null;

/** Probes WebGL once. Returns false in jsdom and on devices without a GL context. */
export function isWebGLAvailable(): boolean {
  if (cached !== null) return cached;
  try {
    if (typeof document === 'undefined') return (cached = false);
    const canvas = document.createElement('canvas');
    const gl = canvas.getContext('webgl2') ?? canvas.getContext('webgl');
    cached = Boolean(gl);
  } catch {
    cached = false;
  }
  return cached;
}

/** Test hook: force the probe result (e.g. the E2E "WebGL disabled" scenario). */
export function overrideWebGL(value: boolean | null): void {
  cached = value;
}

/** `?renderer=2d` in the URL forces the fallback regardless of capability (used by E2E and support). */
export function forcedRenderer(): '2d' | null {
  if (typeof window === 'undefined') return null;
  return new URLSearchParams(window.location.search).get('renderer') === '2d' ? '2d' : null;
}
