"use client";

import Link from "next/link";
import { usePathname, useRouter } from "next/navigation";
import { createContext, useCallback, useContext, useEffect, useMemo, useSyncExternalStore } from "react";
import { api, ApiError } from "@/lib/api";
import { clearSession, parseSession, readRawSession, subscribeToSession } from "@/lib/session";
import type { LoginResponse } from "@/lib/types";
import { Spinner } from "./ui";

type AdminContextValue = {
  session: LoginResponse;
  isOwner: boolean;
  call: <T>(path: string, init?: RequestInit) => Promise<T>;
  signOut: () => void;
};

const AdminContext = createContext<AdminContextValue | null>(null);

export function useAdmin() {
  const value = useContext(AdminContext);
  if (!value) throw new Error("useAdmin must be used inside AdminShell");
  return value;
}

export function AdminShell({ children, ownerOnly = false }: { children: React.ReactNode; ownerOnly?: boolean }) {
  const router = useRouter();
  const pathname = usePathname();
  // "server" while rendering on the server, where sessionStorage doesn't exist.
  const raw = useSyncExternalStore(subscribeToSession, readRawSession, () => "server");
  const session = useMemo(() => (raw === "server" ? null : parseSession(raw)), [raw]);

  useEffect(() => {
    if (raw !== "server" && !session) router.replace("/admin/login");
  }, [raw, session, router]);

  const signOut = useCallback(() => {
    clearSession();
    router.replace("/admin/login");
  }, [router]);

  const call = useCallback(
    async <T,>(path: string, init: RequestInit = {}) => {
      try {
        return await api<T>(path, { ...init, token: session?.token });
      } catch (e) {
        if (e instanceof ApiError && e.status === 401) signOut();
        throw e;
      }
    },
    [session, signOut],
  );

  if (!session) {
    return (
      <div className="p-8">
        <Spinner />
      </div>
    );
  }

  const isOwner = session.user.role === "Owner";
  const links = [
    { href: "/admin", label: "Calendar", show: true },
    { href: "/admin/reports", label: "No-show report", show: isOwner },
    { href: "/admin/messages", label: "Messages", show: isOwner },
  ];

  return (
    <AdminContext.Provider value={{ session, isOwner, call, signOut }}>
      <div className="min-h-screen bg-stone-50">
        <header className="border-b border-stone-200 bg-white">
          <div className="mx-auto flex max-w-7xl flex-wrap items-center justify-between gap-3 px-4 py-3">
            <div className="flex items-center gap-6">
              <Link href="/" className="font-display text-lg font-semibold">
                Lumen <span className="text-rose-600">Admin</span>
              </Link>
              <nav className="flex gap-1 text-sm">
                {links
                  .filter((l) => l.show)
                  .map((l) => (
                    <Link
                      key={l.href}
                      href={l.href}
                      aria-current={pathname === l.href ? "page" : undefined}
                      className={`rounded-lg px-3 py-1.5 ${pathname === l.href ? "bg-rose-50 font-medium text-rose-700" : "text-stone-600 hover:bg-stone-100"}`}
                    >
                      {l.label}
                    </Link>
                  ))}
              </nav>
            </div>
            <div className="flex items-center gap-3 text-sm">
              <span className="text-stone-600">
                {session.user.displayName} · {session.user.role}
              </span>
              <button onClick={signOut} className="rounded-lg px-3 py-1.5 text-stone-600 hover:bg-stone-100">
                Sign out
              </button>
            </div>
          </div>
        </header>
        <main className="mx-auto max-w-7xl px-4 py-6">
          {ownerOnly && !isOwner ? (
            <p className="rounded-xl bg-amber-50 p-4 text-sm text-amber-900">This page is for the salon owner.</p>
          ) : (
            children
          )}
        </main>
      </div>
    </AdminContext.Provider>
  );
}
