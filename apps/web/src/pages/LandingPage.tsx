import { lazy, Suspense, useState } from 'react';
import { useNavigate } from 'react-router';
import { ArrowRight, Boxes, ClipboardList, Move3d, ShieldCheck } from 'lucide-react';
import { useLoadDemo } from '../api/projects';
import { useReducedMotion } from '../app/preferences';
import { Button, LinkButton, useToast } from '../components/ui';
import { isWebGLAvailable } from '../components/plan/webgl';
import { describeError } from '../api/http';
import styles from './LandingPage.module.css';

const LandingDemo = lazy(() => import('./LandingDemo'));

function StaticComposition() {
  // Reduced-motion / no-WebGL stand-in: the same van and stack as a flat drawing.
  return (
    <svg
      className={styles.static}
      viewBox="0 0 320 200"
      role="img"
      aria-label="Boxes, a desk and a mattress arranged inside a van"
    >
      <rect
        x="20"
        y="30"
        width="280"
        height="150"
        rx="4"
        fill="var(--color-surface-1)"
        stroke="var(--border-strong)"
        strokeWidth="2"
      />
      <line
        x1="80"
        y1="180"
        x2="240"
        y2="180"
        stroke="var(--color-accent)"
        strokeWidth="5"
        strokeLinecap="round"
      />
      <rect x="30" y="40" width="60" height="60" fill="#a0714f" />
      <rect x="95" y="40" width="60" height="60" fill="#a0714f" />
      <rect x="160" y="40" width="45" height="45" fill="#658b6f" />
      <rect x="30" y="105" width="140" height="35" fill="#80694d" />
      <rect x="180" y="100" width="60" height="60" fill="#a65f5f" />
      <rect x="30" y="145" width="150" height="25" fill="#4f86c6" />
      <rect x="210" y="40" width="80" height="20" fill="#7b6ca8" />
      <text
        x="160"
        y="195"
        textAnchor="middle"
        fill="var(--color-text-muted)"
        fontSize="10"
        fontFamily="var(--font-mono)"
      >
        door
      </text>
    </svg>
  );
}

export default function LandingPage() {
  const reducedMotion = useReducedMotion();
  const [playing, setPlaying] = useState(true);
  const [skipped, setSkipped] = useState(false);
  const loadDemo = useLoadDemo();
  const toast = useToast();
  const navigate = useNavigate();
  const canAnimate =
    !reducedMotion &&
    !skipped &&
    isWebGLAvailable() &&
    (typeof navigator === 'undefined' || (navigator.hardwareConcurrency ?? 4) >= 2);

  return (
    <div className={styles.landing}>
      <section className={styles.hero}>
        <div className={styles.heroText}>
          <p className="eyebrow">Van and storage packing planner</p>
          <h1 className={styles.headline}>Know how it all fits before you lift a box.</h1>
          <p className="lede">
            Describe your van or storage unit and what you need to move. MoveStack works out a
            credible, checked packing plan, shows it in 3D, and gives you a step-by-step loading
            list for moving day.
          </p>
          <div className={styles.ctas}>
            <LinkButton to="/start" size="large" icon={<ArrowRight size={18} aria-hidden="true" />}>
              Start planning — no account needed
            </LinkButton>
            <Button
              variant="secondary"
              size="large"
              loading={loadDemo.isPending}
              onClick={() =>
                loadDemo.mutate(undefined, {
                  onSuccess: ({ project }) => void navigate(`/projects/${project.id}?tab=plans`),
                  onError: (error) => toast(describeError(error), 'error'),
                })
              }
            >
              Try the demo move
            </Button>
          </div>
          <p className="faint small">
            Guest projects are kept for 30 days. Items are planned as rectangular boxes.
          </p>
        </div>
        <div className={styles.heroVisual}>
          {canAnimate ? (
            <Suspense fallback={<StaticComposition />}>
              <LandingDemo playing={playing} onDone={() => setPlaying(false)} />
            </Suspense>
          ) : (
            <StaticComposition />
          )}
          {canAnimate ? (
            <div className={styles.visualControls}>
              <button type="button" onClick={() => setSkipped(true)}>
                Skip animation
              </button>
              {!playing ? (
                <button
                  type="button"
                  onClick={() => {
                    setSkipped(true);
                    window.setTimeout(() => {
                      setSkipped(false);
                      setPlaying(true);
                    }, 0);
                  }}
                >
                  Replay
                </button>
              ) : null}
            </div>
          ) : null}
        </div>
      </section>

      <section className={styles.steps} aria-label="How it works">
        <article className={styles.stepCard}>
          <Boxes size={22} aria-hidden="true" />
          <h2>1. Describe</h2>
          <p>
            Pick a van or unit (or type your own measurements), add boxes and furniture from
            editable presets.
          </p>
        </article>
        <article className={styles.stepCard}>
          <ShieldCheck size={22} aria-hidden="true" />
          <h2>2. Check</h2>
          <p>
            Mark what must stay upright, what is fragile, what can take weight, and what you need
            first.
          </p>
        </article>
        <article className={styles.stepCard}>
          <Move3d size={22} aria-hidden="true" />
          <h2>3. Compare and adjust</h2>
          <p>
            Several candidate layouts are scored and explained. Drag items in 3D; every move is
            validated.
          </p>
        </article>
        <article className={styles.stepCard}>
          <ClipboardList size={22} aria-hidden="true" />
          <h2>4. Load</h2>
          <p>
            A phone-friendly checklist shows step N of M, where each item goes, and lets you tick it
            off.
          </p>
        </article>
      </section>

      <section className={styles.honest}>
        <h2>What it is — and is not</h2>
        <div className="grid-2">
          <p>
            MoveStack is a deterministic packing heuristic: twelve strategies, every placement
            checked against walls, door, stacking rules, support and payload, then ranked with a
            transparent score. Same input, same plan.
          </p>
          <p>
            It is not a certified load calculation. It does not model straps, friction, soft items
            squashing, or axle loads. Measure your real space and use the plan as a well-reasoned
            starting point.
          </p>
        </div>
      </section>
    </div>
  );
}
