import { useEffect, useMemo, useRef, useState } from "react";
import type { Room } from "./types";

type Props = {
  rooms: Room[];
  selected: string | null;
  onSelect: (name: string | null) => void;
};

type View = { zoom: number; cx: number; cy: number };

const MIN_ZOOM = 0.6;
const MAX_ZOOM = 12;

export function MapView({ rooms, selected, onSelect }: Props) {
  const bounds = useMemo(() => {
    let minX = Infinity;
    let minZ = Infinity;
    let maxX = -Infinity;
    let maxZ = -Infinity;

    for (const room of rooms) {
      minX = Math.min(minX, room.x);
      minZ = Math.min(minZ, room.z);
      maxX = Math.max(maxX, room.x + room.width);
      maxZ = Math.max(maxZ, room.z + room.height);
    }

    if (!Number.isFinite(minX)) return { minX: 0, minZ: 0, maxX: 8, maxZ: 6 };

    return { minX, minZ, maxX, maxZ };
  }, [rooms]);

  const width = Math.max(8, bounds.maxX - bounds.minX + 4);
  const height = Math.max(6, bounds.maxZ - bounds.minZ + 4);
  const home = { cx: (bounds.minX + bounds.maxX) / 2, cy: (bounds.minZ + bounds.maxZ) / 2 };

  const [view, setView] = useState<View>({ zoom: 1, cx: home.cx, cy: home.cy });
  const svg = useRef<SVGSVGElement | null>(null);
  const drag = useRef<{ px: number; py: number; cx: number; cy: number } | null>(null);
  const moved = useRef(false);

  useEffect(() => {
    setView({ zoom: 1, cx: home.cx, cy: home.cy });
  }, [home.cx, home.cy]);

  const vw = width / view.zoom;
  const vh = height / view.zoom;
  const box = `${view.cx - vw / 2} ${view.cy - vh / 2} ${vw} ${vh}`;
  const showLabels = view.zoom >= 1;

  function zoomBy(factor: number) {
    setView((current) => ({ ...current, zoom: Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, current.zoom * factor)) }));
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

    const rect = element.getBoundingClientRect();
    const perPixel = vw / rect.width;

    if (Math.abs(event.clientX - start.px) + Math.abs(event.clientY - start.py) > 4) moved.current = true;

    setView((current) => ({
      zoom: current.zoom,
      cx: start.cx - (event.clientX - start.px) * perPixel,
      cy: start.cy - (event.clientY - start.py) * perPixel,
    }));
  }

  function onPointerUp() {
    drag.current = null;
  }

  const firstX = Math.floor(bounds.minX) - 1;
  const firstZ = Math.floor(bounds.minZ) - 1;
  const lastX = Math.ceil(bounds.maxX) + 1;
  const lastZ = Math.ceil(bounds.maxZ) + 1;
  const lines: React.ReactNode[] = [];
  const grid = view.zoom >= 0.85 && lastX - firstX < 400 && lastZ - firstZ < 400;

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
        viewBox={box}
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
        {grid && (
          <g stroke="rgba(255,255,255,0.045)" strokeWidth={1} vectorEffect="non-scaling-stroke">
            {lines}
          </g>
        )}

        {rooms.map((room) => {
          const active = room.name === selected;
          const hasError = room.findings.some((finding) => finding.level === "error");
          const hasWarning = room.findings.some((finding) => finding.level === "warning");
          const stroke = active ? "var(--amber)" : hasError ? "var(--red)" : hasWarning ? "var(--amber)" : room.hex;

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

                onSelect(room.name);
              }}
              style={{ cursor: "pointer" }}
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
          onClick={() => setView({ zoom: 1, cx: home.cx, cy: home.cy })}
          title="Fit the map"
          aria-label="Fit the map"
        >
          ⤢
        </button>
      </div>
    </div>
  );
}
