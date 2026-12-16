import { useEffect, useRef, useState } from 'react';
import { Pause, Play, RotateCcw, SkipBack, SkipForward } from 'lucide-react';
import { IconButton, Select } from '../ui';
import type { PlanViewModel } from './planView';
import styles from './plan.module.css';

export interface SequenceState {
  /** Number of items currently shown (0 … boxes.length). */
  step: number;
  playing: boolean;
  speed: number;
}

export function useSequencePlayer(total: number, reducedMotion: boolean) {
  const [state, setState] = useState<SequenceState>({ step: total, playing: false, speed: 1 });
  const [lastTotal, setLastTotal] = useState(total);
  const timer = useRef<number | null>(null);

  if (lastTotal !== total) {
    // Plan changed size (e.g. a different candidate): keep the step inside the new range.
    setLastTotal(total);
    setState((current) => ({
      ...current,
      // "Showing everything" stays "showing everything" when the box count changes.
      step: current.step >= lastTotal ? total : Math.min(current.step, total),
    }));
  }

  useEffect(() => {
    if (!state.playing || state.step >= total) return;
    const interval = (reducedMotion ? 1600 : 900) / state.speed;
    timer.current = window.setTimeout(
      () =>
        setState((current) => {
          const step = Math.min(total, current.step + 1);
          return { ...current, step, playing: step < total };
        }),
      interval,
    );
    return () => {
      if (timer.current) window.clearTimeout(timer.current);
    };
  }, [state.playing, state.step, state.speed, total, reducedMotion]);

  return {
    state,
    play: () =>
      setState((current) => ({
        ...current,
        playing: true,
        step: current.step >= total ? 0 : current.step,
      })),
    pause: () => setState((current) => ({ ...current, playing: false })),
    next: () =>
      setState((current) => ({
        ...current,
        playing: false,
        step: Math.min(total, current.step + 1),
      })),
    previous: () =>
      setState((current) => ({ ...current, playing: false, step: Math.max(0, current.step - 1) })),
    restart: () => setState((current) => ({ ...current, playing: false, step: 0 })),
    showAll: () => setState((current) => ({ ...current, playing: false, step: total })),
    seek: (step: number) =>
      setState((current) => ({
        ...current,
        playing: false,
        step: Math.max(0, Math.min(total, step)),
      })),
    setSpeed: (speed: number) => setState((current) => ({ ...current, speed })),
  };
}

export function SequenceControls({
  model,
  player,
}: {
  model: PlanViewModel;
  player: ReturnType<typeof useSequencePlayer>;
}) {
  const total = model.boxes.length;
  const { step, playing, speed } = player.state;
  const current = step > 0 ? model.boxes[step - 1] : undefined;
  return (
    <div className={styles.sequence} role="group" aria-label="Loading sequence">
      <IconButton label="Restart sequence" onClick={player.restart} variant="secondary">
        <RotateCcw size={16} aria-hidden="true" />
      </IconButton>
      <IconButton
        label="Previous step"
        onClick={player.previous}
        variant="secondary"
        disabled={step === 0}
      >
        <SkipBack size={16} aria-hidden="true" />
      </IconButton>
      <IconButton
        label={playing ? 'Pause' : 'Play sequence'}
        onClick={playing ? player.pause : player.play}
        variant="primary"
      >
        {playing ? <Pause size={16} aria-hidden="true" /> : <Play size={16} aria-hidden="true" />}
      </IconButton>
      <IconButton
        label="Next step"
        onClick={player.next}
        variant="secondary"
        disabled={step >= total}
      >
        <SkipForward size={16} aria-hidden="true" />
      </IconButton>
      <Select
        aria-label="Playback speed"
        value={speed}
        onChange={(event) => player.setSpeed(Number(event.target.value))}
        style={{ width: 'auto', minHeight: 40 }}
      >
        <option value={0.5}>0.5×</option>
        <option value={1}>1×</option>
        <option value={2}>2×</option>
        <option value={4}>4×</option>
      </Select>
      <div className={styles.sequenceStep} aria-live="polite" aria-atomic="true">
        <span className="muted small">
          Step {step} of {total}
        </span>
        <strong>
          {step === 0 ? 'Empty — press play or next' : current ? `${current.label}` : ''}
        </strong>
      </div>
      <input
        className={styles.sequenceRange}
        type="range"
        min={0}
        max={total}
        value={step}
        onChange={(event) => player.seek(Number(event.target.value))}
        aria-label="Sequence position"
        aria-valuetext={`Step ${step} of ${total}`}
      />
    </div>
  );
}
