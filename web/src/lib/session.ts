import type { LoginResponse } from "./types";

const KEY = "salon-saas-admin-session";

/**
 * The admin token lives in sessionStorage, so it's gone when the tab closes.
 * For a production salon, an httpOnly cookie set by the API would be the safer choice (see README).
 */
export function saveSession(session: LoginResponse) {
  sessionStorage.setItem(KEY, JSON.stringify(session));
}

export function readRawSession(): string | null {
  return sessionStorage.getItem(KEY);
}

export function parseSession(raw: string | null, now: Date = new Date()): LoginResponse | null {
  if (!raw) return null;
  try {
    const session = JSON.parse(raw) as LoginResponse;
    // A session saved before businesses existed has no business: treat it as signed out.
    if (!session.token || !session.business?.slug || new Date(session.expiresAtUtc) <= now) return null;
    return session;
  } catch {
    return null;
  }
}

export function clearSession() {
  sessionStorage.removeItem(KEY);
}

export function subscribeToSession(onChange: () => void) {
  window.addEventListener("storage", onChange);
  return () => window.removeEventListener("storage", onChange);
}
