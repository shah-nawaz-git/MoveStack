import type { PlanViewModel, ViewBox } from './planView';
import styles from './plan.module.css';

interface PlanScene2DProps {
  model: PlanViewModel;
  visibleIds: ReadonlySet<string> | null;
  selectedId: string | null;
  invalidIds: ReadonlySet<string>;
  showLabels: boolean;
  onSelect: (id: string | null) => void;
  interactive?: boolean;
}

/**
 * Orthographic SVG fallback: a top view (looking down, door at the bottom edge) and a side view
 * (looking from the right wall, door on the right). Works without WebGL and prints cleanly.
 */
export function PlanScene2D({
  model,
  visibleIds,
  selectedId,
  invalidIds,
  showLabels,
  onSelect,
  interactive = true,
}: PlanScene2DProps) {
  const { space, boxes } = model;
  const shown = boxes.filter((box) => !visibleIds || visibleIds.has(box.id));
  const scale = 400 / Math.max(space.widthMm, space.depthMm, space.heightMm);
  const pad = 24;
  const topW = space.widthMm * scale;
  const topH = space.depthMm * scale;
  const sideW = space.depthMm * scale;
  const sideH = space.heightMm * scale;

  const renderBox = (box: ViewBox, view: 'top' | 'side') => {
    const selected = box.id === selectedId;
    const invalid = invalidIds.has(box.id);
    const rect =
      view === 'top'
        ? { x: pad + box.x * scale, y: pad + box.z * scale, w: box.ex * scale, h: box.ez * scale }
        : {
            x: pad + box.z * scale,
            y: pad + (space.heightMm - box.y - box.ey) * scale,
            w: box.ez * scale,
            h: box.ey * scale,
          };
    return (
      <g
        key={`${view}-${box.id}`}
        className={styles.svgBox}
        data-selected={selected || undefined}
        data-invalid={invalid || undefined}
        role={interactive ? 'button' : 'img'}
        tabIndex={interactive ? 0 : undefined}
        aria-label={`${box.label}, step ${box.sequenceIndex + 1}${invalid ? ', invalid' : ''}`}
        aria-pressed={interactive ? selected : undefined}
        onClick={interactive ? () => onSelect(box.id) : undefined}
        onKeyDown={
          interactive
            ? (event) => {
                if (event.key === 'Enter' || event.key === ' ') {
                  event.preventDefault();
                  onSelect(box.id);
                }
              }
            : undefined
        }
      >
        <rect
          x={rect.x}
          y={rect.y}
          width={rect.w}
          height={rect.h}
          fill={box.color}
          fillOpacity={0.85}
          stroke={
            invalid ? 'var(--color-danger)' : selected ? 'var(--color-accent)' : 'rgba(0,0,0,0.45)'
          }
          strokeWidth={selected || invalid ? 3 : 1}
          strokeDasharray={invalid ? '4 3' : undefined}
          rx={2}
        />
        {rect.w > 26 && rect.h > 16 ? (
          <text
            x={rect.x + rect.w / 2}
            y={rect.y + rect.h / 2}
            className={styles.svgText}
            textAnchor="middle"
            dominantBaseline="central"
          >
            {showLabels && rect.w > 70 ? box.label : box.sequenceIndex + 1}
          </text>
        ) : null}
      </g>
    );
  };

  return (
    <div className={styles.svgWrap} data-testid="plan-2d">
      <figure className={styles.svgFigure}>
        <svg
          viewBox={`0 0 ${topW + pad * 2} ${topH + pad * 2}`}
          className={styles.svg}
          aria-labelledby="plan-top-title"
        >
          <title id="plan-top-title">Top view, door at the bottom</title>
          <rect x={pad} y={pad} width={topW} height={topH} className={styles.svgSpace} />
          {gridLines(space.widthMm, space.depthMm, scale, pad)}
          {shown.map((box) => renderBox(box, 'top'))}
          <line
            x1={pad + ((space.widthMm - space.doorWidthMm) / 2) * scale}
            y1={pad + topH}
            x2={pad + ((space.widthMm + space.doorWidthMm) / 2) * scale}
            y2={pad + topH}
            className={styles.svgDoor}
          />
          <text
            x={pad + topW / 2}
            y={pad + topH + 16}
            className={styles.svgCaption}
            textAnchor="middle"
          >
            door
          </text>
          <text x={pad + topW / 2} y={pad - 8} className={styles.svgCaption} textAnchor="middle">
            back wall
          </text>
        </svg>
        <figcaption className={styles.svgCaptionText}>Top view</figcaption>
      </figure>
      <figure className={styles.svgFigure}>
        <svg
          viewBox={`0 0 ${sideW + pad * 2} ${sideH + pad * 2}`}
          className={styles.svg}
          aria-labelledby="plan-side-title"
        >
          <title id="plan-side-title">Side view, door on the right</title>
          <rect x={pad} y={pad} width={sideW} height={sideH} className={styles.svgSpace} />
          {gridLines(space.depthMm, space.heightMm, scale, pad)}
          {[...shown]
            .sort((a, b) => a.x - b.x)
            .reverse()
            .map((box) => renderBox(box, 'side'))}
          <line
            x1={pad + sideW}
            y1={pad + (space.heightMm - space.doorHeightMm) * scale}
            x2={pad + sideW}
            y2={pad + sideH}
            className={styles.svgDoor}
          />
          <text
            x={pad + sideW + 8}
            y={pad + sideH / 2}
            className={styles.svgCaption}
            transform={`rotate(90 ${pad + sideW + 8} ${pad + sideH / 2})`}
            textAnchor="middle"
          >
            door
          </text>
        </svg>
        <figcaption className={styles.svgCaptionText}>Side view</figcaption>
      </figure>
    </div>
  );
}

function gridLines(width: number, height: number, scale: number, pad: number) {
  const step = width > 5000 || height > 5000 ? 1000 : 500;
  const lines = [];
  for (let x = step; x < width; x += step) {
    lines.push(
      <line
        key={`v${x}`}
        x1={pad + x * scale}
        y1={pad}
        x2={pad + x * scale}
        y2={pad + height * scale}
        className={styles.svgGrid}
      />,
    );
  }
  for (let y = step; y < height; y += step) {
    lines.push(
      <line
        key={`h${y}`}
        x1={pad}
        y1={pad + y * scale}
        x2={pad + width * scale}
        y2={pad + y * scale}
        className={styles.svgGrid}
      />,
    );
  }
  return lines;
}
