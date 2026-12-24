"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useState } from "react";
import { Card, ErrorNote } from "@/components/ui";
import { api, ApiError } from "@/lib/api";
import { saveSession } from "@/lib/session";
import type { LoginResponse } from "@/lib/types";

const demoAccounts = [
  { label: "Lumen owner", email: "owner@lumen.example", note: "Studio plan: every calendar, setup, report, billing" },
  { label: "Lumen stylist", email: "maya@lumen.example", note: "Staff role: sees only Maya's own calendar" },
  { label: "Northside owner", email: "owner@northside.example", note: "Starter trial: a separate business with its own data" },
];

export default function LoginPage() {
  const router = useRouter();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const session = await api<LoginResponse>("/api/auth/login", { method: "POST", body: JSON.stringify({ email, password }) });
      saveSession(session);
      router.replace("/admin");
    } catch (err) {
      setError(err instanceof ApiError ? err.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <main className="flex min-h-screen items-center justify-center bg-stone-50 px-4">
      <div className="w-full max-w-sm">
        <Link href="/" className="font-display mb-6 block text-center text-2xl font-semibold">
          Salon Booking <span className="text-rose-600">SaaS</span>
        </Link>
        <Card className="p-6">
          <form onSubmit={submit} className="space-y-4">
            <div>
              <label htmlFor="email" className="mb-1 block text-sm font-medium">Email</label>
              <input id="email" type="email" autoComplete="username" required value={email} onChange={(e) => setEmail(e.target.value)}
                className="w-full rounded-lg border border-stone-300 px-3 py-2 text-sm focus:border-rose-500 focus:outline-none focus:ring-2 focus:ring-rose-200" />
            </div>
            <div>
              <label htmlFor="password" className="mb-1 block text-sm font-medium">Password</label>
              <input id="password" type="password" autoComplete="current-password" required value={password} onChange={(e) => setPassword(e.target.value)}
                className="w-full rounded-lg border border-stone-300 px-3 py-2 text-sm focus:border-rose-500 focus:outline-none focus:ring-2 focus:ring-rose-200" />
            </div>
            {error && <ErrorNote message={error} />}
            <button type="submit" disabled={busy} className="w-full rounded-full bg-rose-600 py-2.5 font-medium text-white hover:bg-rose-700 disabled:opacity-60">
              {busy ? "Signing in…" : "Sign in"}
            </button>
          </form>
        </Card>
        <p className="mt-4 text-center text-sm text-stone-600">
          New here?{" "}
          <Link href="/signup" className="text-rose-700 underline">
            Start a free trial
          </Link>
        </p>

        <div className="mt-6 rounded-2xl border border-dashed border-stone-300 p-4 text-sm">
          <p className="font-medium">Demo accounts (password: demo1234)</p>
          <ul className="mt-2 space-y-2">
            {demoAccounts.map((a) => (
              <li key={a.email}>
                <button type="button" onClick={() => { setEmail(a.email); setPassword("demo1234"); }} className="text-left text-rose-700 hover:underline">
                  {a.label}: {a.email}
                </button>
                <span className="block text-xs text-stone-500">{a.note}</span>
              </li>
            ))}
          </ul>
        </div>
      </div>
    </main>
  );
}
