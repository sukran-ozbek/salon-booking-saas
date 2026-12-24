import Link from "next/link";

/** Header of a business's public booking page. */
export function SiteHeader({ slug, name }: { slug: string; name?: string | null }) {
  return (
    <header className="border-b border-stone-200 bg-white/80 backdrop-blur">
      <div className="mx-auto flex max-w-5xl items-center justify-between px-4 py-4">
        <Link href={`/s/${slug}`} className="font-display text-xl font-semibold tracking-tight">
          {name ?? "\u00a0"}
        </Link>
        <nav className="flex items-center gap-4 text-sm">
          <Link href={`/s/${slug}/book`} className="rounded-full bg-rose-600 px-4 py-2 font-medium text-white hover:bg-rose-700">
            Book now
          </Link>
          <Link href="/admin/login" className="text-stone-600 hover:text-stone-900">
            Staff login
          </Link>
        </nav>
      </div>
    </header>
  );
}

/** A small "powered by" line, so visitors can find the platform. */
export function PoweredBy() {
  return (
    <footer className="border-t border-stone-200 py-6 text-center text-xs text-stone-500">
      Online booking by{" "}
      <Link href="/" className="font-medium text-stone-700 hover:underline">
        Salon Booking SaaS
      </Link>
    </footer>
  );
}
