import { useMemo, useState } from 'react';
import type { ItemPreset, ItemTypeDetail, ProjectDetail, UnitSystem } from '../../api/types';
import { describeError, isApiError, isConflict } from '../../api/http';
import {
  useAddItem,
  useDeleteItem,
  useExpansion,
  usePresets,
  useUpdateItem,
} from '../../api/projects';
import { Alert, Button, ConfirmDialog, Dialog, useToast } from '../../components/ui';
import { useQueryClient } from '@tanstack/react-query';
import { projectKeys } from '../../api/projects';
import { CapacityPanel } from './CapacityPanel';
import { ItemForm } from './ItemForm';
import { ItemList } from './ItemList';
import { PresetPicker } from './PresetPicker';
import {
  draftFromItem,
  draftFromPreset,
  emptyItemDraft,
  nextColor,
  toItemInput,
  type ItemDraft,
} from './itemDraft';

interface ItemEditorProps {
  project: ProjectDetail;
  system: UnitSystem;
  showRules?: boolean;
}

/** Shared by the wizard (steps 2 and 3) and the workspace Items tab. */
export function ItemEditor({ project, system, showRules = true }: ItemEditorProps) {
  const presets = usePresets();
  const expansion = useExpansion(project.id);
  const addItem = useAddItem();
  const updateItem = useUpdateItem();
  const deleteItem = useDeleteItem();
  const toast = useToast();
  const queryClient = useQueryClient();
  const [draft, setDraft] = useState<ItemDraft>(() =>
    emptyItemDraft(nextColor(project.itemTypes.length)),
  );
  const [editing, setEditing] = useState<ItemTypeDetail | null>(null);
  const [editDraft, setEditDraft] = useState<ItemDraft | null>(null);
  const [deleting, setDeleting] = useState<ItemTypeDetail | null>(null);
  const [customOpen, setCustomOpen] = useState(false);

  const totalInstances = project.itemTypes.reduce((sum, item) => sum + item.quantity, 0);
  const remaining = Math.max(0, 100 - totalInstances);
  const busy = addItem.isPending || updateItem.isPending || deleteItem.isPending;
  const oversized = useMemo(
    () =>
      new Map(
        (expansion.data?.oversized ?? []).map((entry) => [entry.itemTypeId, entry.reason] as const),
      ),
    [expansion.data],
  );

  const handleConflict = (error: unknown) => {
    if (isConflict(error)) {
      void queryClient.invalidateQueries({ queryKey: projectKeys.detail(project.id) });
      toast('This project changed in another tab — reloaded the latest version.', 'error');
      return true;
    }
    return false;
  };

  const pickPreset = async (preset: ItemPreset) => {
    const existing = project.itemTypes.find(
      (item) => item.label.toLowerCase() === preset.label.toLowerCase(),
    );
    if (remaining <= 0) {
      toast('The 100-item limit is reached. Remove something to add more.', 'error');
      return;
    }
    try {
      if (existing) {
        await updateItem.mutateAsync({
          id: project.id,
          itemId: existing.id,
          expectedVersion: project.version,
          ...toItemInput({ ...draftFromItem(existing), quantity: existing.quantity + 1 }),
        });
      } else {
        await addItem.mutateAsync({
          id: project.id,
          expectedVersion: project.version,
          ...toItemInput(draftFromPreset(preset)),
        });
      }
    } catch (error) {
      if (!handleConflict(error)) toast(describeError(error), 'error');
    }
  };

  const submitCustom = async (value: ItemDraft) => {
    try {
      await addItem.mutateAsync({
        id: project.id,
        expectedVersion: project.version,
        ...toItemInput(value),
      });
      setDraft(emptyItemDraft(nextColor(project.itemTypes.length + 1)));
      toast(`Added ${value.label.trim()}.`, 'success');
    } catch (error) {
      if (!handleConflict(error) && !isApiError(error)) toast(describeError(error), 'error');
      if (isApiError(error) && Object.keys(error.fieldErrors).length === 0)
        toast(describeError(error), 'error');
    }
  };

  const changeQuantity = async (item: ItemTypeDetail, quantity: number) => {
    try {
      await updateItem.mutateAsync({
        id: project.id,
        itemId: item.id,
        expectedVersion: project.version,
        ...toItemInput({ ...draftFromItem(item), quantity }),
      });
    } catch (error) {
      if (!handleConflict(error)) toast(describeError(error), 'error');
    }
  };

  const saveEdit = async (value: ItemDraft) => {
    if (!editing) return;
    try {
      await updateItem.mutateAsync({
        id: project.id,
        itemId: editing.id,
        expectedVersion: project.version,
        ...toItemInput(value),
      });
      setEditing(null);
      setEditDraft(null);
      toast('Item updated.', 'success');
    } catch (error) {
      if (!handleConflict(error) && !isApiError(error)) toast(describeError(error), 'error');
    }
  };

  const confirmDelete = async () => {
    if (!deleting) return;
    try {
      await deleteItem.mutateAsync({
        id: project.id,
        itemId: deleting.id,
        expectedVersion: project.version,
      });
      toast(`Removed ${deleting.label}.`);
    } catch (error) {
      if (!handleConflict(error)) toast(describeError(error), 'error');
    } finally {
      setDeleting(null);
    }
  };

  const serverErrors = isApiError(addItem.error) ? addItem.error.fieldErrors : {};

  return (
    <div className="workspace-layout">
      <div className="stack" style={{ gap: 'var(--space-6)' }}>
        <section className="stack" style={{ gap: 'var(--space-3)' }}>
          <div className="row-between">
            <h3>Add from presets</h3>
            <Button
              variant="secondary"
              size="small"
              onClick={() => setCustomOpen((open) => !open)}
              aria-expanded={customOpen}
            >
              {customOpen ? 'Hide custom item' : 'Custom item'}
            </Button>
          </div>
          {presets.data ? (
            <PresetPicker
              presets={presets.data.items}
              items={project.itemTypes}
              system={system}
              onPick={(preset) => void pickPreset(preset)}
              disabled={busy}
            />
          ) : presets.isError ? (
            <Alert tone="danger">
              Presets could not be loaded. You can still add custom items.
            </Alert>
          ) : null}
          <p className="faint small">{presets.data?.disclaimer}</p>
        </section>

        {customOpen ? (
          <section className="stack" style={{ gap: 'var(--space-3)' }}>
            <h3>Describe your own item</h3>
            <ItemForm
              draft={draft}
              onChange={setDraft}
              onSubmit={submitCustom}
              submitLabel="Add item"
              system={system}
              remainingInstances={remaining}
              busy={addItem.isPending}
              serverErrors={serverErrors}
              showRules={showRules}
            />
          </section>
        ) : null}

        <section className="stack" style={{ gap: 'var(--space-3)' }}>
          <div className="row-between">
            <h3>Your items</h3>
            <span className="muted small mono">{totalInstances} / 100 items</span>
          </div>
          <ItemList
            items={project.itemTypes}
            system={system}
            oversized={oversized}
            remainingInstances={remaining}
            onQuantity={(item, quantity) => void changeQuantity(item, quantity)}
            onEdit={(item) => {
              setEditing(item);
              setEditDraft(draftFromItem(item));
            }}
            onDelete={setDeleting}
            busy={busy}
          />
        </section>
      </div>

      <CapacityPanel project={project} expansion={expansion.data} system={system} />

      <Dialog
        open={editing !== null}
        onOpenChange={(open) => {
          if (!open) {
            setEditing(null);
            setEditDraft(null);
          }
        }}
        title={editing ? `Edit ${editing.label}` : 'Edit item'}
      >
        {editing && editDraft ? (
          <ItemForm
            draft={editDraft}
            onChange={setEditDraft}
            onSubmit={saveEdit}
            onCancel={() => {
              setEditing(null);
              setEditDraft(null);
            }}
            submitLabel="Save changes"
            system={system}
            remainingInstances={remaining + editing.quantity}
            busy={updateItem.isPending}
            serverErrors={isApiError(updateItem.error) ? updateItem.error.fieldErrors : {}}
          />
        ) : null}
      </Dialog>

      <ConfirmDialog
        open={deleting !== null}
        onOpenChange={(open) => {
          if (!open) setDeleting(null);
        }}
        title={deleting ? `Remove ${deleting.label}?` : 'Remove item'}
        description="The item type and all of its copies are removed from this project. Existing plans keep their own copy of the items they were generated from."
        confirmLabel="Remove"
        busy={deleteItem.isPending}
        onConfirm={() => void confirmDelete()}
      />
    </div>
  );
}
