declare global {
  interface Window {
    __APP_CONFIG__?: { apiBaseUrl?: string };
  }
}

/**
 * Backend URL. In Docker it comes from /config.js, written at container start from API_BASE_URL,
 * so the same image works anywhere. In development it comes from VITE_API_BASE_URL.
 */
export const apiBaseUrl = (
  (typeof window !== 'undefined' ? window.__APP_CONFIG__?.apiBaseUrl : undefined) ||
  import.meta.env.VITE_API_BASE_URL ||
  'http://localhost:8080'
).replace(/\/+$/, '');
