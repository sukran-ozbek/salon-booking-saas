import { describe, expect, it } from "vitest";
import { slugProblem, suggestSlug } from "./slug";

describe("suggestSlug", () => {
  it("turns a business name into an address", () => {
    expect(suggestSlug("Lumen Hair & Beauty")).toBe("lumen-hair-beauty");
    expect(suggestSlug("  Çiçek Güzellik Salonu! ")).toBe("cicek-guzellik-salonu");
    expect(suggestSlug("Işık Kuaför")).toBe("isik-kuafor");
  });

  it("keeps addresses within 40 characters", () => {
    expect(suggestSlug("a".repeat(60)).length).toBe(40);
  });
});

describe("slugProblem", () => {
  it("accepts good addresses", () => {
    expect(slugProblem("fern-nails")).toBeNull();
  });

  it("explains bad or reserved ones", () => {
    expect(slugProblem("ab")).toMatch(/3 to 40/);
    expect(slugProblem("Fern")).toMatch(/lowercase/);
    expect(slugProblem("lu--men")).toMatch(/single hyphens/);
    expect(slugProblem("admin")).toMatch(/reserved/);
  });
});
