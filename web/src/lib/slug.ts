/** Same rules as the API (SlugRules), so the sign-up form can explain a bad address before sending it. */
export const RESERVED_SLUGS = new Set([
  "admin", "api", "app", "billing", "book", "dashboard", "demo", "help", "login", "manage", "pricing",
  "s", "settings", "signup", "status", "support", "www",
]);

/** "Lumen Hair & Beauty" -> "lumen-hair-beauty". */
export function suggestSlug(businessName: string): string {
  const dashed = businessName
    .trim()
    .toLowerCase()
    .normalize("NFKD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/ı/g, "i")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "");
  return dashed.slice(0, 40).replace(/-+$/, "");
}

export function slugProblem(slug: string): string | null {
  if (!slug) return "Choose an address for your booking page.";
  if (!/^[a-z0-9](?:[a-z0-9-]{1,38}[a-z0-9])$/.test(slug))
    return "Use 3 to 40 lowercase letters, numbers or hyphens, starting and ending with a letter or number.";
  if (slug.includes("--")) return "Use single hyphens only.";
  if (RESERVED_SLUGS.has(slug)) return "That address is reserved. Try another one.";
  return null;
}
