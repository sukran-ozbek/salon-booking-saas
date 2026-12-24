"use client";

import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Spinner } from "@/components/ui";
import type { NotificationEntry } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function MessagesPage() {
  return (
    <AdminShell ownerOnly>
      <Messages />
    </AdminShell>
  );
}

function Messages() {
  const { call } = useAdmin();
  const { data, error, loading, reload } = useLoad(() => call<NotificationEntry[]>("/api/admin/notifications?take=100"), "messages");

  return (
    <div className="space-y-4">
      <div className="flex items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-semibold">Messages to customers</h1>
          <p className="text-sm text-stone-500">Confirmations, reminders and cancellations, newest first.</p>
        </div>
        <button onClick={reload} className="rounded-lg border border-stone-300 bg-white px-3 py-1.5 text-sm hover:bg-stone-100">Refresh</button>
      </div>
      {loading && <Spinner />}
      {error && <ErrorNote message={error.message} onRetry={reload} />}
      {data && data.length === 0 && (
        <Card className="p-6 text-sm text-stone-500">No messages yet. Make a booking on the public site and its confirmation shows up here.</Card>
      )}
      <ul className="space-y-3">
        {data?.map((m) => (
          <li key={m.id}>
            <Card className="p-4">
              <details>
                <summary className="flex cursor-pointer list-none flex-wrap items-center justify-between gap-2">
                  <span>
                    <span className="mr-2 rounded bg-stone-100 px-1.5 py-0.5 text-xs uppercase tracking-wide text-stone-600">{m.channel}</span>
                    <span className="font-medium">{m.subject}</span>
                    <span className="block text-sm text-stone-500">
                      {m.kind} to {m.recipient} · {new Date(m.createdAtUtc).toLocaleString("en-GB", { dateStyle: "medium", timeStyle: "short" })}
                    </span>
                  </span>
                  <span className={`rounded-full px-2 py-0.5 text-xs ${m.simulated ? "bg-violet-50 text-violet-700" : m.delivered ? "bg-emerald-50 text-emerald-700" : "bg-red-50 text-red-700"}`}>
                    {m.simulated ? "Demo, not sent" : m.delivered ? "Sent" : "Failed"}
                  </span>
                </summary>
                <pre className="mt-3 whitespace-pre-wrap rounded-lg bg-stone-50 p-3 font-sans text-sm text-stone-700">{m.body}</pre>
                {m.error && <p className="mt-2 text-xs text-red-700">{m.error}</p>}
              </details>
            </Card>
          </li>
        ))}
      </ul>
    </div>
  );
}
