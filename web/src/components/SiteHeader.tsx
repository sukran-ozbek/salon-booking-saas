import Link from "next/link";

export function SiteHeader() {
  return (
    <header className="border-b border-stone-200 bg-white/80 backdrop-blur">
      <div className="mx-auto flex max-w-5xl items-center justify-between px-4 py-4">
        <Link href="/" className="font-display text-xl font-semibold tracking-tight">
          Lumen <span className="text-rose-600">Hair &amp; Beauty</span>
        </Link>
        <nav className="flex items-center gap-4 text-sm">
          <Link href="/book" className="rounded-full bg-rose-600 px-4 py-2 font-medium text-white hover:bg-rose-700">
            Book now
          </Link>
          <Link href="/admin" className="text-stone-600 hover:text-stone-900">
            Staff login
          </Link>
        </nav>
      </div>
    </header>
  );
}
