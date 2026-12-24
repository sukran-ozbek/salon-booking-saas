import type { Metadata } from "next";
import { Fraunces, Geist } from "next/font/google";
import "./globals.css";

const geist = Geist({ variable: "--font-geist-sans", subsets: ["latin", "latin-ext"] });
const fraunces = Fraunces({ variable: "--font-fraunces", subsets: ["latin"] });

export const metadata: Metadata = {
  title: "Salon Booking SaaS · Online booking for salons",
  description:
    "Multi-tenant booking platform demo: businesses sign up, choose a plan and take online bookings with staff calendars, reminders and a no-show report. All data is fictional and payments run in test mode.",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return (
    <html lang="en">
      <body className={`${geist.variable} ${fraunces.variable} antialiased`}>{children}</body>
    </html>
  );
}
