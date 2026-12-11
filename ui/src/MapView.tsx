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
import type { Room } from "./types";

type Props = {
  rooms: Room[];
  selected: string | null;
  onSelect: (name: string | null) => void;
};

export function MapView({ rooms, selected, onSelect }: Props) {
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
              <title>{`${room.name} · ${room.area} · cell ${room.x}, ${room.z}`}</title>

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
