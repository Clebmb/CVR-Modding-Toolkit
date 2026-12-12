import { useEffect, useMemo, useRef, useState } from "react";
import {
  boundsOf,
  gridVisible,
  homeView,
  labelsVisible,
  viewBox,
  viewportRect,
  zoomed,
  type View,
} from "./mapGeometry";
import type { Room, RoomActorInfo, RoomArtRoom } from "./types";

type Props = {
  rooms: Room[];
  selected: string | null;
  onSelect: (name: string | null) => void;
  /** Art and actors per room, from the server cache. Empty until a switch is on. */
  art?: Record<string, RoomArtRoom>;
  showArt?: boolean;
  showActors?: boolean;
  /** The rooms the view draws now, so the page asks only for those. */
  onVisible?: (rooms: string[]) => void;
  /** A click puts a thing in the room, instead of picking the room. */
  placing?: boolean;
  /** Where the click landed in the room, in world units, or null when the room's size is unknown. */
  onPlace?: (room: Room, point: { x: number; z: number } | null) => void;
};

/** How many rooms the view asks for at once. */
const WANTED = 8;

/** BG1, BG2, then FG, which is the order the game draws them. */
const ORDER = ["BG1", "BG2", "FG"];

function rank(name: string): number {
  const index = ORDER.indexOf(name);
  return index < 0 ? ORDER.length : index;
}

/** A class this build cannot place, kept visible and said to be unknown. */
export function unknownClass(name: string): boolean {
  return name.length === 0 || /unknown|^actor$|^object$|^default__/i.test(name);
}

export function MapView({ rooms, selected, onSelect, art = {}, showArt = false, showActors = false, onVisible, placing = false, onPlace }: Props) {
  const bounds = useMemo(() => boundsOf(rooms), [rooms]);
  const home = useMemo(() => homeView(bounds), [bounds]);
  const [view, setView] = useState<View>(home);
  const svg = useRef<SVGSVGElement | null>(null);
  const drag = useRef<{ px: number; py: number; cx: number; cy: number } | null>(null);
  const moved = useRef(false);

  useEffect(() => {
    setView(home);
  }, [home.cx, home.cy]);

  const frame = viewportRect(bounds, view);
  const showLabels = labelsVisible(view);

  // Only the rooms in view are asked for, after the view settles, so a pan does
  // not send a request for every frame.
  useEffect(() => {
    if (!onVisible) return;

    const inside = rooms
      .filter(
        (room) =>
          room.x + room.width >= frame.x &&
          room.x <= frame.x + frame.width &&
          room.z + room.height >= frame.y &&
          room.z <= frame.y + frame.height,
      )
      .map((room) => room.name)
      .slice(0, WANTED);

    const timer = setTimeout(() => onVisible(inside), 260);
    return () => clearTimeout(timer);
  }, [frame.x, frame.y, frame.width, frame.height, rooms, onVisible]);

  function zoomBy(factor: number) {
    setView((current) => zoomed(current, factor));
  }

  function onPointerDown(event: React.PointerEvent<SVGSVGElement>) {
    if (event.button !== 0) return;

    drag.current = { px: event.clientX, py: event.clientY, cx: view.cx, cy: view.cy };
    moved.current = false;
  }

  function onPointerMove(event: React.PointerEvent<SVGSVGElement>) {
    const start = drag.current;
    const element = svg.current;
    if (!start || !element) return;

    if (Math.abs(event.clientX - start.px) + Math.abs(event.clientY - start.py) > 4) moved.current = true;

    const rect = element.getBoundingClientRect();

    setView({
      zoom: view.zoom,
      cx: start.cx - (event.clientX - start.px) * (frame.width / Math.max(1, rect.width)),
      cy: start.cy - (event.clientY - start.py) * (frame.height / Math.max(1, rect.height)),
    });
  }

  function onPointerUp() {
    drag.current = null;
  }

  /**
   * Where a click landed inside a room. The room's world size comes with its tile
   * layer, so this says null rather than guess when the size is not known.
   */
  function pointOf(event: React.MouseEvent, room: Room): { x: number; z: number } | null {
    const element = svg.current;
    const matrix = element?.getScreenCTM();

    if (!element || !matrix) return null;

    const point = element.createSVGPoint();
    point.x = event.clientX;
    point.y = event.clientY;

    const local = point.matrixTransform(matrix.inverse());
    const layer = (art[room.name]?.layers ?? []).find((item) => item.worldWidth > 0);

    if (!layer) return null;

    const fx = (local.x - room.x) / Math.max(1, room.width);
    const fz = (local.y - room.z) / Math.max(1, room.height);

    return { x: Math.round(fx * layer.worldWidth), z: Math.round(fz * layer.worldHeight) };
  }

  /**
   * Where an actor stands inside its room. An actor's x and z are world units of
   * the room, and the room's tile map world size comes with the layer. Without a
   * size the mark goes to the middle, never to a guessed corner.
   */
  function place(room: Room, actor: RoomActorInfo): { cx: number; cy: number } {
    const layer = (art[room.name]?.layers ?? []).find((item) => item.worldWidth > 0);
    const worldWidth = layer?.worldWidth ?? 0;
    const worldHeight = layer?.worldHeight ?? 0;

    if (worldWidth <= 0 || worldHeight <= 0) {
      return { cx: room.x + room.width / 2, cy: room.z + room.height / 2 };
    }

    const fx = Math.min(1, Math.max(0, actor.x / worldWidth));
    const fz = Math.min(1, Math.max(0, actor.z / worldHeight));

    return { cx: room.x + room.width * fx, cy: room.z + room.height * fz };
  }

  // The cell grid covers what is on screen, not only the rooms, so it never
  // leaves a lighter rectangle around the castle.
  const firstX = Math.floor(frame.x);
  const firstZ = Math.floor(frame.y);
  const lastX = Math.ceil(frame.x + frame.width);
  const lastZ = Math.ceil(frame.y + frame.height);
  const lines: React.ReactNode[] = [];
  const grid = gridVisible(bounds, view);

  if (grid) {
    for (let x = firstX; x <= lastX; x++) {
      lines.push(<line key={`x${x}`} x1={x} y1={firstZ} x2={x} y2={lastZ} />);
    }
    for (let z = firstZ; z <= lastZ; z++) {
      lines.push(<line key={`z${z}`} x1={firstX} y1={z} x2={lastX} y2={z} />);
    }
  }

  return (
    <div className="map">
      <svg
        ref={svg}
        viewBox={viewBox(bounds, view)}
        onPointerDown={onPointerDown}
        onPointerMove={onPointerMove}
        onPointerUp={onPointerUp}
        onPointerCancel={onPointerUp}
        onPointerLeave={onPointerUp}
        onWheel={(event) => zoomBy(Math.exp(-event.deltaY * 0.0012))}
        onClick={() => {
          if (moved.current) {
            moved.current = false;
            return;
          }

          onSelect(null);
        }}
      >
        <defs>
          <pattern id="cvr-dots" width="1" height="1" patternUnits="userSpaceOnUse">
            <circle cx="0.5" cy="0.5" r="0.038" fill="rgba(255,255,255,0.13)" />
          </pattern>
          <clipPath id="cvr-room-clip">
            {rooms.map((room) => (
              <rect key={room.name} x={room.x} y={room.z} width={room.width} height={room.height} />
            ))}
          </clipPath>
        </defs>

        <rect
          data-map-background="true"
          x={frame.x}
          y={frame.y}
          width={frame.width}
          height={frame.height}
          fill="url(#cvr-dots)"
          pointerEvents="none"
        />

        {grid && (
          <g stroke="rgba(255,255,255,0.035)" strokeWidth={1} vectorEffect="non-scaling-stroke">
            {lines}
          </g>
        )}

        {rooms.map((room) => {
          const active = room.name === selected;
          const hasError = room.findings.some((finding) => finding.level === "error");
          const hasWarning = room.findings.some((finding) => finding.level === "warning");
          const stroke = active ? "var(--amber)" : hasError ? "var(--red)" : hasWarning ? "var(--amber)" : room.hex;
          const entry = art[room.name];
          const layers = showArt && entry ? [...entry.layers].sort((left, right) => rank(left.name) - rank(right.name)) : [];

          return (
            <g
              key={room.name}
              data-room={room.name}
              onClick={(event) => {
                event.stopPropagation();

                if (moved.current) {
                  moved.current = false;
                  return;
                }

                if (placing && onPlace) {
                  onPlace(room, pointOf(event, room));
                  return;
                }

                onSelect(room.name);
              }}
              style={{ cursor: placing ? "crosshair" : "pointer" }}
            >
              <rect
                x={room.x}
                y={room.z}
                width={room.width}
                height={room.height}
                rx={0.07}
                fill={room.hex}
                fillOpacity={active ? 0.44 : 0.2}
                stroke={stroke}
                strokeOpacity={active ? 1 : 0.9}
                strokeWidth={active ? 2.2 : hasError || hasWarning ? 1.6 : 1}
                strokeDasharray={hasError || hasWarning ? "4 2" : undefined}
                vectorEffect="non-scaling-stroke"
              />
              <title>{`${room.name} · ${room.area} · cell ${room.x}, ${room.z}`}</title>

              {layers
                .filter((layer) => layer.image)
                .map((layer) => (
                  <image
                    key={layer.name}
                    data-art-layer={`${room.name}-${layer.name}`}
                    href={`data:image/png;base64,${layer.image}`}
                    x={room.x}
                    y={room.z}
                    width={room.width}
                    height={room.height}
                    preserveAspectRatio="none"
                    clipPath="url(#cvr-room-clip)"
                    pointerEvents="none"
                  />
                ))}

              {showActors &&
                (entry?.actors ?? []).map((actor, index) => {
                  const { cx, cy } = place(room, actor);
                  const unknown = unknownClass(actor.class);
                  const sprite = entry?.sprites?.find((item) => item.class === actor.class);
                  const text = `${actor.class} ${actor.name} at (${Math.round(actor.x)}, ${Math.round(actor.y)}, ${Math.round(actor.z)})${unknown ? " · unknown class" : ""}`;

                  // The real image, when the class has one, at the actor's own place.
                  const tall = 0.5;
                  const wide = sprite && sprite.height > 0 ? (tall * sprite.width) / sprite.height : tall;

                  return (
                    <g
                      key={`${actor.name}-${index}`}
                      data-actor={actor.name}
                      data-class={actor.class}
                      data-unknown={unknown ? "true" : "false"}
                      data-sprite={sprite?.image ? "true" : "false"}
                      pointerEvents="none"
                    >
                      {sprite?.image ? (
                        <image
                          href={`data:image/png;base64,${sprite.image}`}
                          x={cx - wide / 2}
                          y={cy - tall / 2}
                          width={wide}
                          height={tall}
                          preserveAspectRatio="none"
                          style={{ imageRendering: "pixelated" }}
                        />
                      ) : (
                        <circle
                          cx={cx}
                          cy={cy}
                          r={0.055}
                          fill={unknown ? "var(--red)" : "var(--green)"}
                          fillOpacity={0.9}
                          stroke="rgba(0,0,0,0.6)"
                          strokeWidth={0.6}
                          vectorEffect="non-scaling-stroke"
                        />
                      )}
                      <title>{text}</title>
                    </g>
                  );
                })}

              {room.save && <circle cx={room.x + room.width - 0.22} cy={room.z + 0.22} r={0.1} fill="var(--green)" />}

              {showLabels && room.width >= 2 && (
                <text className="room-label" x={room.x + 0.08} y={room.z + Math.min(0.42, room.height - 0.1)}>
                  {room.name}
                </text>
              )}
            </g>
          );
        })}
      </svg>

      <div className="map__tools">
        <button className="icon-btn" onClick={() => zoomBy(1.25)} title="Zoom in" aria-label="Zoom in">
          +
        </button>
        <button className="icon-btn" onClick={() => zoomBy(0.8)} title="Zoom out" aria-label="Zoom out">
          −
        </button>
        <button
          className="icon-btn"
          onClick={() => setView(home)}
          title="Fit the map"
          aria-label="Fit the map"
        >
          ⤢
        </button>
      </div>
    </div>
  );
}
