import {
  Component,
  lazy,
  Suspense,
  useMemo,
  useRef,
  useState,
  type ErrorInfo,
  type ReactNode,
} from 'react';
import { Box, Camera, Expand, Eye, EyeOff, Grid2x2, ListOrdered, Tag } from 'lucide-react';
import type { UnitSystem } from '../../api/types';
import { usePreferences, useReducedMotion } from '../../app/preferences';
import { Alert, IconButton, Spinner } from '../ui';
import type { PlanSceneHandle, PlanSceneProps } from './PlanScene';
import { PlanScene2D } from './PlanScene2D';
import { PlanTextual } from './PlanTextual';
import { SequenceControls, useSequencePlayer } from './SequenceControls';
import type { PlanViewModel } from './planView';
import { forcedRenderer, isWebGLAvailable } from './webgl';
import styles from './plan.module.css';

const PlanScene = lazy(() => import('./PlanScene'));

export interface PlanViewerProps {
  model: PlanViewModel;
  system: UnitSystem;
  selectedId: string | null;
  invalidIds?: ReadonlySet<string>;
  onSelect: (id: string | null) => void;
  editable?: boolean;
  onDragStart?: (id: string) => void;
  onDrag?: (id: string, xMm: number, zMm: number) => void;
  onDragEnd?: (id: string, xMm: number, zMm: number) => void;
  /** Externally controlled sequence step (e.g. loading-day mode); undefined = built-in player. */
  step?: number;
  showSequenceControls?: boolean;
  snapshotFileName?: string;
}

const noInvalid: ReadonlySet<string> = new Set();

/**
 * Chooses 3D (WebGL, lazy chunk) or the 2D SVG fallback, and layers the sequence player, label
 * toggles and the textual alternative on top. Never blocks the page on WebGL initialisation.
 */
export function PlanViewer({
  model,
  system,
  selectedId,
  invalidIds = noInvalid,
  onSelect,
  editable = false,
  onDragStart,
  onDrag,
  onDragEnd,
  step,
  showSequenceControls = true,
  snapshotFileName = 'movestack-plan.png',
}: PlanViewerProps) {
  const rendererPreference = usePreferences((state) => state.renderer);
  const showLabels = usePreferences((state) => state.showLabels);
  const setShowLabels = usePreferences((state) => state.setShowLabels);
  const reducedMotion = useReducedMotion();
  const webgl = useMemo(() => isWebGLAvailable(), []);
  const forced = forcedRenderer();
  const [preferredMode, setMode] = useState<'3d' | '2d'>(() =>
    rendererPreference === '2d' ? '2d' : '3d',
  );
  const [exploded, setExploded] = useState(false);
  const [showText, setShowText] = useState(false);
  const [sceneFailed, setSceneFailed] = useState(false);
  const sceneRef = useRef<PlanSceneHandle>(null);
  const player = useSequencePlayer(model.boxes.length, reducedMotion);
  // Capability and the `?renderer=2d` override always win over the user's toggle.
  const mode: '3d' | '2d' = !webgl || forced === '2d' || sceneFailed ? '2d' : preferredMode;

  const effectiveStep = step ?? player.state.step;
  const visibleIds = useMemo<ReadonlySet<string> | null>(() => {
    if (effectiveStep >= model.boxes.length) return null;
    return new Set(model.boxes.slice(0, effectiveStep).map((box) => box.id));
  }, [effectiveStep, model.boxes]);

  const sceneProps: PlanSceneProps = {
    model,
    visibleIds,
    selectedId,
    invalidIds,
    showLabels,
    exploded,
    editable,
    reducedMotion,
    onSelect,
    ...(onDragStart ? { onDragStart } : {}),
    ...(onDrag ? { onDrag } : {}),
    ...(onDragEnd ? { onDragEnd } : {}),
  };

  const snapshot = () => {
    const url = sceneRef.current?.snapshot();
    if (!url) return;
    const link = document.createElement('a');
    link.href = url;
    link.download = snapshotFileName;
    link.click();
  };

  return (
    <div className={styles.viewer} data-mode={mode}>
      {mode === '3d' && !sceneFailed ? (
        <div className={styles.canvasWrap}>
          <SceneBoundary onError={() => setSceneFailed(true)}>
            <Suspense
              fallback={
                <div className={styles.overlay}>
                  <Spinner label="Loading 3D view" />
                </div>
              }
            >
              <PlanScene ref={sceneRef} {...sceneProps} />
            </Suspense>
          </SceneBoundary>
          <span className={styles.hint} aria-hidden="true">
            Drag to orbit · scroll to zoom{editable ? ' · drag an item to move it' : ''}
          </span>
        </div>
      ) : (
        <>
          {!webgl || sceneFailed ? (
            <div style={{ padding: 'var(--space-3) var(--space-3) 0' }}>
              <Alert tone="neutral">
                {sceneFailed
                  ? 'The 3D view could not start on this device, so the 2D plan is shown instead.'
                  : '3D graphics are not available in this browser, so the plan is shown in 2D. Everything else works the same.'}
              </Alert>
            </div>
          ) : null}
          <PlanScene2D
            model={model}
            visibleIds={visibleIds}
            selectedId={selectedId}
            invalidIds={invalidIds}
            showLabels={showLabels}
            onSelect={onSelect}
          />
        </>
      )}

      <div className={styles.toolbar}>
        <div className={styles.toolbarGroup} role="group" aria-label="View options">
          {webgl && forced !== '2d' && !sceneFailed ? (
            <button
              type="button"
              className={styles.toggle}
              aria-pressed={mode === '2d'}
              onClick={() => setMode(mode === '2d' ? '3d' : '2d')}
            >
              {mode === '2d' ? (
                <Box size={14} aria-hidden="true" />
              ) : (
                <Grid2x2 size={14} aria-hidden="true" />
              )}
              {mode === '2d' ? 'Switch to 3D' : '2D views'}
            </button>
          ) : null}
          <button
            type="button"
            className={styles.toggle}
            aria-pressed={showLabels}
            onClick={() => setShowLabels(!showLabels)}
          >
            <Tag size={14} aria-hidden="true" /> Labels
          </button>
          {mode === '3d' ? (
            <button
              type="button"
              className={styles.toggle}
              aria-pressed={exploded}
              onClick={() => setExploded((value) => !value)}
            >
              <Expand size={14} aria-hidden="true" /> Spread out
            </button>
          ) : null}
          <button
            type="button"
            className={styles.toggle}
            aria-pressed={showText}
            onClick={() => setShowText((value) => !value)}
            aria-controls="plan-text"
          >
            <ListOrdered size={14} aria-hidden="true" /> As text
          </button>
          {step === undefined ? (
            <button
              type="button"
              className={styles.toggle}
              aria-pressed={visibleIds !== null}
              onClick={() => (visibleIds === null ? player.restart() : player.showAll())}
            >
              {visibleIds === null ? (
                <EyeOff size={14} aria-hidden="true" />
              ) : (
                <Eye size={14} aria-hidden="true" />
              )}
              {visibleIds === null ? 'Hide unloaded' : 'Show all'}
            </button>
          ) : null}
        </div>
        {mode === '3d' ? (
          <div className={styles.toolbarGroup}>
            <IconButton
              label="Reset camera"
              size="small"
              onClick={() => sceneRef.current?.resetCamera()}
            >
              <Camera size={16} aria-hidden="true" />
            </IconButton>
            <button type="button" className={styles.toggle} onClick={snapshot}>
              Save PNG
            </button>
          </div>
        ) : null}
      </div>

      {showSequenceControls && step === undefined ? (
        <SequenceControls model={model} player={player} />
      ) : null}

      <div
        id="plan-text"
        className={showText ? undefined : 'visually-hidden'}
        style={
          showText ? { padding: 'var(--space-4)', borderTop: '1px solid var(--border)' } : undefined
        }
      >
        <PlanTextual
          model={model}
          system={system}
          currentStep={effectiveStep > 0 ? effectiveStep - 1 : undefined}
          onSelect={onSelect}
          selectedId={selectedId}
        />
      </div>
    </div>
  );
}

class SceneBoundary extends Component<
  { children: ReactNode; onError: () => void },
  { failed: boolean }
> {
  override state = { failed: false };

  static getDerivedStateFromError() {
    return { failed: true };
  }

  override componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('3D scene failed', error, info.componentStack);
    this.props.onError();
  }

  override render() {
    return this.state.failed ? null : this.props.children;
  }
}
