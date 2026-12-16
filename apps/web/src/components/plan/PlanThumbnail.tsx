import type { PlanViewModel } from './planView';
import styles from './plan.module.css';

/** Deterministic SVG top-view thumbnail for candidate comparison (no WebGL needed). */
export function PlanThumbnail({ model, title }: { model: PlanViewModel; title: string }) {
  const { space, boxes } = model;
  const scale = 160 / Math.max(space.widthMm, space.depthMm);
  const w = space.widthMm * scale;
  const d = space.depthMm * scale;
  return (
    <svg
      className={styles.thumb}
      viewBox={`-4 -4 ${w + 8} ${d + 12}`}
      role="img"
      aria-label={`${title}: top view of ${boxes.length} placed items`}
    >
      <rect
        x={0}
        y={0}
        width={w}
        height={d}
        fill="var(--color-surface-0)"
        stroke="var(--border-strong)"
      />
      {[...boxes]
        .sort((a, b) => a.y - b.y)
        .map((box) => (
          <rect
            key={box.id}
            x={box.x * scale}
            y={box.z * scale}
            width={box.ex * scale}
            height={box.ez * scale}
            fill={box.color}
            fillOpacity={0.9}
            stroke="rgba(0,0,0,0.5)"
            strokeWidth={0.6}
          />
        ))}
      <line
        x1={((space.widthMm - space.doorWidthMm) / 2) * scale}
        y1={d + 2}
        x2={((space.widthMm + space.doorWidthMm) / 2) * scale}
        y2={d + 2}
        stroke="var(--color-accent)"
        strokeWidth={3}
        strokeLinecap="round"
      />
    </svg>
  );
}
