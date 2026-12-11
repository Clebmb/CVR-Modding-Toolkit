/** What a key press asks the page to do. */
export type Shortcut =
  | { kind: "undo" }
  | { kind: "redo" }
  | { kind: "duplicate" }
  | { kind: "remove" }
  | { kind: "clear" }
  | { kind: "nudge"; dx: number; dz: number };

/** The parts of a key event the shortcuts look at, so a test can make one. */
export type KeyLike = {
  key: string;
  ctrlKey?: boolean;
  metaKey?: boolean;
  shiftKey?: boolean;
  altKey?: boolean;
  target?: { tagName?: string; isContentEditable?: boolean } | null;
};

const EDITABLE = new Set(["INPUT", "TEXTAREA", "SELECT"]);

/** True when the key went into a field, where the page must not act on it. */
export function isEditable(target: KeyLike["target"]): boolean {
  if (!target) return false;
  if (target.isContentEditable) return true;
  return EDITABLE.has((target.tagName ?? "").toUpperCase());
}

/** How far one arrow key moves a room, and how far with Shift held. */
export const NUDGE_STEP = 1;
export const NUDGE_FAST = 10;

/**
 * What a key press means for the page. Null means "not ours", so the browser
 * keeps the key.
 */
export function shortcutFor(event: KeyLike): Shortcut | null {
  if (isEditable(event.target)) return null;

  const command = Boolean(event.ctrlKey || event.metaKey);

  if (command && !event.altKey) {
    const key = event.key.toLowerCase();

    if (key === "z") return event.shiftKey ? { kind: "redo" } : { kind: "undo" };
    if (key === "y") return { kind: "redo" };
    if (key === "d") return { kind: "duplicate" };
  }

  if (event.altKey) return null;

  if (event.key === "Delete" || event.key === "Backspace") return { kind: "remove" };
  if (event.key === "Escape") return { kind: "clear" };

  const step = event.shiftKey ? NUDGE_FAST : NUDGE_STEP;

  switch (event.key) {
    case "ArrowLeft":
      return { kind: "nudge", dx: -step, dz: 0 };
    case "ArrowRight":
      return { kind: "nudge", dx: step, dz: 0 };
    case "ArrowUp":
      return { kind: "nudge", dx: 0, dz: -step };
    case "ArrowDown":
      return { kind: "nudge", dx: 0, dz: step };
    default:
      return null;
  }
}
