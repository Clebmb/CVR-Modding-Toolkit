import { describe, expect, it } from "vitest";
import { unknownClass } from "./MapView";

describe("actor classes on the map", () => {
  it("keeps a known blueprint class as it is", () => {
    expect(unknownClass("BP_CandleLarge_DAC_C")).toBe(false);
    expect(unknownClass("Brush")).toBe(false);
  });

  it("marks a class this build cannot place", () => {
    expect(unknownClass("")).toBe(true);
    expect(unknownClass("Actor")).toBe(true);
    expect(unknownClass("Unknown_42")).toBe(true);
  });
});
