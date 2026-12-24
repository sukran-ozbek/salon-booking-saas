"use client";

import { useParams } from "next/navigation";
import { Suspense } from "react";
import { BookingWizard } from "@/components/BookingWizard";
import { PoweredBy, SiteHeader } from "@/components/SiteHeader";
import { DemoBanner, Spinner } from "@/components/ui";
import { api } from "@/lib/api";
import type { SalonInfo } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function BookPage() {
  const { slug } = useParams<{ slug: string }>();
  const { data: salon } = useLoad(() => api<SalonInfo>(`/api/t/${encodeURIComponent(slug)}`), slug);

  return (
    <>
      <DemoBanner />
      <SiteHeader slug={slug} name={salon?.name} />
      <main className="mx-auto max-w-3xl px-4 py-10">
        <Suspense fallback={<Spinner />}>
          <BookingWizard slug={slug} />
        </Suspense>
      </main>
      <PoweredBy />
    </>
  );
}
