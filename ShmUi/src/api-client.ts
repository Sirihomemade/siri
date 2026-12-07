const configuredApiBaseUrl = String(import.meta.env.VITE_API_BASE_URL || "").trim();
const localApiBaseUrl = /^localhost$|^127\./.test(window.location.hostname)
  ? "http://localhost:5156/api"
  : "/api";
const apiBaseUrl = (configuredApiBaseUrl || localApiBaseUrl).replace(/\/+$/, "");

export function apiUrl(path: string) {
  return `${apiBaseUrl}${path.startsWith("/") ? path : `/${path}`}`;
}

export async function request<T>(path: string, options?: RequestInit): Promise<T> {
  const token = localStorage.getItem("northstar-token");
  const response = await fetch(apiUrl(path), {
    ...options,
    headers: {
      "Content-Type": "application/json",
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...options?.headers,
    },
  });
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw new Error(body.error || `Request failed (${response.status}).`);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}
