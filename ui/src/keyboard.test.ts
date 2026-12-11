import { describe, expect, it } from "vitest";
import { isEditable, shortcutFor, NUDGE_FAST, NUDGE_STEP } from "./keyboard";

describe("shortcutFor", () => {
  it("takes a change back with Ctrl+Z and puts it back with Ctrl+Shift+Z or Ctrl+Y", () => {
    expect(shortcutFor({ key: "z", ctrlKey: true })).toEqual({ kind: "undo" });
    expect(shortcutFor({ key: "Z", ctrlKey: true, shiftKey: true })).toEqual({ kind: "redo" });
    expect(shortcutFor({ key: "y", ctrlKey: true })).toEqual({ kind: "redo" });
  });

  it("works with the Command key too", () => {
    expect(shortcutFor({ key: "z", metaKey: true })).toEqual({ kind: "undo" });
  });

  it("duplicates with Ctrl+D and removes with Delete or Backspace", () => {
    expect(shortcutFor({ key: "d", ctrlKey: true })).toEqual({ kind: "duplicate" });
    expect(shortcutFor({ key: "Delete" })).toEqual({ kind: "remove" });
    expect(shortcutFor({ key: "Backspace" })).toEqual({ kind: "remove" });
  });

  it("clears the selection with Escape", () => {
    expect(shortcutFor({ key: "Escape" })).toEqual({ kind: "clear" });
  });

  it("nudges one cell, or ten with Shift", () => {
    expect(shortcutFor({ key: "ArrowLeft" })).toEqual({ kind: "nudge", dx: -NUDGE_STEP, dz: 0 });
    expect(shortcutFor({ key: "ArrowRight" })).toEqual({ kind: "nudge", dx: NUDGE_STEP, dz: 0 });
    expect(shortcutFor({ key: "ArrowUp" })).toEqual({ kind: "nudge", dx: 0, dz: -NUDGE_STEP });
    expect(shortcutFor({ key: "ArrowDown", shiftKey: true })).toEqual({ kind: "nudge", dx: 0, dz: NUDGE_FAST });
  });

  it("leaves the browser alone for plain letters and other keys", () => {
    expect(shortcutFor({ key: "z" })).toBeNull();
    expect(shortcutFor({ key: "a" })).toBeNull();
    expect(shortcutFor({ key: "F5" })).toBeNull();
  });

  it("ignores Ctrl+Alt, which some layouts use for other things", () => {
    expect(shortcutFor({ key: "z", ctrlKey: true, altKey: true })).toBeNull();
  });

  it("does nothing while a field has the keys", () => {
    expect(shortcutFor({ key: "z", ctrlKey: true, target: { tagName: "INPUT" } })).toBeNull();
    expect(shortcutFor({ key: "Delete", target: { tagName: "TEXTAREA" } })).toBeNull();
    expect(shortcutFor({ key: "ArrowRight", target: { tagName: "SELECT" } })).toBeNull();
    expect(shortcutFor({ key: "Delete", target: { tagName: "DIV", isContentEditable: true } })).toBeNull();
  });
});

describe("isEditable", () => {
  it("knows fields by tag, whatever their case", () => {
    expect(isEditable({ tagName: "input" })).toBe(true);
    expect(isEditable({ tagName: "BUTTON" })).toBe(false);
    expect(isEditable(null)).toBe(false);
  });
});
