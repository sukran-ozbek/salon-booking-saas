import { Suspense } from "react";
import { BookingWizard } from "@/components/BookingWizard";
import { SiteHeader } from "@/components/SiteHeader";
import { DemoBanner, Spinner } from "@/components/ui";

export const metadata = { title: "Book an appointment · Lumen Hair & Beauty" };

export default function BookPage() {
  return (
    <>
      <DemoBanner />
      <SiteHeader />
      <main className="mx-auto max-w-3xl px-4 py-10">
        <Suspense fallback={<Spinner />}>
          <BookingWizard />
        </Suspense>
      </main>
    </>
  );
}
