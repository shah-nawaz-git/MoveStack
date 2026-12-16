import { useCallback, useEffect, useMemo, useState } from 'react';
import { useQueryClient } from '@tanstack/react-query';
import { Redo2, RotateCcw, Save, Undo2 } from 'lucide-react';
import { describeError, isApiError, isConflict } from '../../api/http';
import { planningKeys, useResetPlan, useSavePlacements } from '../../api/planning';
import type { Plan, UnitSystem } from '../../api/types';
import { ItemInspector } from '../../components/plan/ItemInspector';
import { WarningList } from '../../components/plan/PlanDetails';
import { PlanViewer } from '../../components/plan/PlanViewer';
import { buildViewModel } from '../../components/plan/planView';
import { Alert, Badge, Button, ConfirmDialog, Kbd, useToast } from '../../components/ui';
import {
  selectFirstIssue,
  selectInvalidIds,
  selectIsDirty,
  useEditorStore,
} from '../../editor/store';

interface PlanEditorProps {
  plan: Plan;
  system: UnitSystem;
  editable: boolean;
}

/**
 * Manual 3D editor around the exact persisted plan: select, drag/nudge, rotate, undo/redo (50),
 * reset to the generated layout, and save a revision with optimistic concurrency. Client-side
 * validation gives instant feedback; the server re-validates on save and its answer wins.
 */
export function PlanEditor({ plan, system, editable }: PlanEditorProps) {
  const store = useEditorStore();
  const save = useSavePlacements();
  const reset = useResetPlan();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [confirmReset, setConfirmReset] = useState(false);
  const [conflict, setConflict] = useState<number | null>(null);
  const [serverIssues, setServerIssues] = useState<string[]>([]);

  useEffect(() => {
    if (store.planId !== plan.id || store.planVersion !== plan.version) store.load(plan);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [plan]);

  const model = useMemo(
    () => buildViewModel(plan.space, plan.placements, store.placements, plan.loadingOrder),
    [plan.space, plan.placements, store.placements, plan.loadingOrder],
  );
  const invalidIds = useMemo(() => selectInvalidIds(store), [store]);
  const dirty = selectIsDirty(store);
  const selected = store.selectedId;
  const selectedBox = model.boxes.find((box) => box.id === selected) ?? null;
  const selectedInstance = selected ? (store.byId.get(selected) ?? null) : null;
  const issue = selectFirstIssue(store, selected);
  const valid = store.validation?.isValid ?? true;
  const labelById = useCallback(
    (id: string) => model.boxes.find((box) => box.id === id)?.label ?? id,
    [model.boxes],
  );

  const nudge = useCallback(
    (axis: 'x' | 'y' | 'z', direction: 1 | -1, large: boolean) => {
      if (!selected) return;
      const amount = (large ? 100 : 10) * direction;
      store.move(selected, { [axis]: amount });
    },
    [selected, store],
  );

  useEffect(() => {
    if (!editable) return;
    const handler = (event: KeyboardEvent) => {
      const target = event.target as HTMLElement | null;
      if (
        target &&
        (target.tagName === 'INPUT' ||
          target.tagName === 'TEXTAREA' ||
          target.tagName === 'SELECT' ||
          target.isContentEditable)
      )
        return;
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'z') {
        event.preventDefault();
        if (event.shiftKey) store.redo();
        else store.undo();
        return;
      }
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'y') {
        event.preventDefault();
        store.redo();
        return;
      }
      if (!selected) return;
      const map: Record<string, ['x' | 'y' | 'z', 1 | -1]> = {
        ArrowLeft: ['x', -1],
        ArrowRight: ['x', 1],
        ArrowUp: ['z', -1],
        ArrowDown: ['z', 1],
        PageUp: ['y', 1],
        PageDown: ['y', -1],
      };
      const entry = map[event.key];
      if (entry) {
        event.preventDefault();
        nudge(entry[0], entry[1], event.shiftKey);
      } else if (event.key.toLowerCase() === 'r') {
        event.preventDefault();
        store.rotate(selected, event.shiftKey ? -1 : 1);
      } else if (event.key === 'Escape') {
        store.select(null);
      }
    };
    window.addEventListener('keydown', handler);
    return () => window.removeEventListener('keydown', handler);
  }, [editable, selected, nudge, store]);

  const onSave = async () => {
    setServerIssues([]);
    try {
      const saved = await save.mutateAsync({
        planId: plan.id,
        expectedVersion: store.planVersion,
        placements: store.placements,
      });
      store.markSaved(saved);
      toast('Layout saved.', 'success');
    } catch (error) {
      if (isConflict(error)) {
        setConflict(error.currentVersion);
      } else if (isApiError(error) && error.status === 422) {
        setServerIssues(Object.values(error.fieldErrors).flat());
      } else {
        toast(describeError(error), 'error');
      }
    }
  };

  const reloadLatest = async () => {
    setConflict(null);
    await queryClient.invalidateQueries({ queryKey: planningKeys.plan(plan.id) });
    toast('Loaded the latest saved version. Your unsaved moves were discarded.');
  };

  const onReset = async () => {
    try {
      const restored = await reset.mutateAsync({
        planId: plan.id,
        expectedVersion: store.planVersion,
      });
      store.load(restored);
      toast('Restored the generated layout.');
    } catch (error) {
      if (isConflict(error)) setConflict(error.currentVersion);
      else toast(describeError(error), 'error');
    } finally {
      setConfirmReset(false);
    }
  };

  return (
    <div className="stack" style={{ gap: 'var(--space-4)' }}>
      {editable ? (
        <div className="row-between" role="toolbar" aria-label="Editing">
          <div className="row">
            <Button
              variant="secondary"
              size="small"
              icon={<Undo2 size={14} aria-hidden="true" />}
              onClick={store.undo}
              disabled={store.past.length === 0}
            >
              Undo
            </Button>
            <Button
              variant="secondary"
              size="small"
              icon={<Redo2 size={14} aria-hidden="true" />}
              onClick={store.redo}
              disabled={store.future.length === 0}
            >
              Redo
            </Button>
            <Button
              variant="ghost"
              size="small"
              icon={<RotateCcw size={14} aria-hidden="true" />}
              onClick={() => setConfirmReset(true)}
              disabled={!plan.isManuallyEdited && !dirty}
            >
              Reset to generated
            </Button>
          </div>
          <div className="row">
            {dirty ? (
              <Badge tone={valid ? 'warning' : 'danger'}>
                {valid ? 'Unsaved changes' : 'Invalid layout'}
              </Badge>
            ) : plan.isManuallyEdited ? (
              <Badge>Manually edited</Badge>
            ) : (
              <Badge tone="success">Generated layout</Badge>
            )}
            <Button
              size="small"
              icon={<Save size={14} aria-hidden="true" />}
              onClick={() => void onSave()}
              disabled={!dirty || !valid}
              loading={save.isPending}
            >
              Save layout
            </Button>
          </div>
        </div>
      ) : null}

      {!valid && store.validation ? (
        <Alert tone="danger" role="alert" title="The layout cannot be saved yet">
          {store.validation.issues[0]?.message}{' '}
          {store.validation.issues.length > 1
            ? `(+${store.validation.issues.length - 1} more)`
            : ''}
        </Alert>
      ) : null}
      {serverIssues.length > 0 ? (
        <Alert tone="danger" role="alert" title="The server rejected this layout">
          {serverIssues[0]}
        </Alert>
      ) : null}

      <div className="workspace-layout">
        <PlanViewer
          model={model}
          system={system}
          selectedId={selected}
          invalidIds={invalidIds}
          onSelect={store.select}
          editable={editable}
          onDragStart={() => store.beginGesture()}
          onDrag={(id, x, z) =>
            store.setPosition(
              id,
              { x, y: store.placements.find((p) => p.instanceId === id)?.y ?? 0, z },
              { commit: false, snapDown: true },
            )
          }
          onDragEnd={(id, x, z) =>
            store.setPosition(
              id,
              { x, y: store.placements.find((p) => p.instanceId === id)?.y ?? 0, z },
              { snapDown: true },
            )
          }
          snapshotFileName={`movestack-${plan.label.toLowerCase().replace(/\s+/g, '-')}.png`}
        />
        <div className="stack">
          <ItemInspector
            box={selectedBox}
            instance={selectedInstance}
            issue={issue}
            system={system}
            editable={editable}
            labelById={labelById}
            onNudge={nudge}
            onRotate={() => selected && store.rotate(selected)}
          />
          <section className="stack" style={{ gap: 'var(--space-2)' }} aria-label="Plan notes">
            <h3>About this plan</h3>
            <p className="small">{plan.summary}</p>
            <WarningList warnings={plan.warnings} unplaced={plan.unplaced} />
            {dirty ? (
              <p className="faint small">
                Loading order and warnings refresh when you save. <Kbd>Ctrl</Kbd>+<Kbd>Z</Kbd>{' '}
                undoes.
              </p>
            ) : null}
          </section>
        </div>
      </div>

      <ConfirmDialog
        open={confirmReset}
        onOpenChange={setConfirmReset}
        title="Reset to the generated layout?"
        description="All manual moves on this plan are discarded and the optimizer's original placements are restored."
        confirmLabel="Reset layout"
        busy={reset.isPending}
        onConfirm={() => void onReset()}
      />
      <ConfirmDialog
        open={conflict !== null}
        onOpenChange={(open) => {
          if (!open) setConflict(null);
        }}
        title="This plan changed elsewhere"
        description={`The plan was saved from another tab or device (now version ${conflict ?? ''}). Your unsaved moves were not applied. Reload the latest version to continue; nothing on the server was overwritten.`}
        confirmLabel="Reload latest"
        destructive={false}
        onConfirm={() => void reloadLatest()}
      />
    </div>
  );
}
