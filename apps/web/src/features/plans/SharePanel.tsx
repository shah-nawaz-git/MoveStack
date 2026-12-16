import { useState } from 'react';
import { Check, Copy, Link2, Trash2 } from 'lucide-react';
import { describeError } from '../../api/http';
import { useCreateShare, useRevokeShare, useShares } from '../../api/planning';
import type { CreatedShareLink } from '../../api/types';
import {
  Alert,
  Badge,
  Button,
  Dialog,
  Field,
  FieldSelect,
  IconButton,
  Input,
  useToast,
} from '../../components/ui';
import { formatDate } from '../../lib/format';

export function SharePanel({
  projectId,
  planId,
  disabled,
}: {
  projectId: string;
  planId: string | null;
  disabled?: boolean;
}) {
  const shares = useShares(projectId);
  const create = useCreateShare();
  const revoke = useRevokeShare();
  const toast = useToast();
  const [open, setOpen] = useState(false);
  const [days, setDays] = useState(7);
  const [created, setCreated] = useState<CreatedShareLink | null>(null);
  const [copied, setCopied] = useState(false);
  const url = created ? `${window.location.origin}/s/${created.token}` : '';

  const copy = async () => {
    try {
      await navigator.clipboard.writeText(url);
      setCopied(true);
      window.setTimeout(() => setCopied(false), 2000);
    } catch {
      toast('Copy failed — select the link and copy it manually.', 'error');
    }
  };

  const active = (shares.data ?? []).filter(
    (share) => !share.revokedAt && new Date(share.expiresAt) > new Date(),
  );

  return (
    <section className="stack" style={{ gap: 'var(--space-3)' }} aria-label="Sharing">
      <div className="row-between">
        <h3>Share read-only</h3>
        <Button
          size="small"
          icon={<Link2 size={14} aria-hidden="true" />}
          disabled={disabled || !planId}
          onClick={() => {
            setCreated(null);
            setOpen(true);
          }}
        >
          New link
        </Button>
      </div>
      <p className="muted small">
        Anyone with the link sees the selected plan, the space and the item list — never your notes,
        email or other projects. Links expire and can be revoked here.
      </p>
      {active.length > 0 ? (
        <ul style={{ margin: 0, padding: 0, listStyle: 'none' }} className="stack">
          {active.map((share) => (
            <li key={share.id} className="row-between">
              <span className="small">
                <span className="mono">{share.tokenPrefix}…</span>{' '}
                <span className="muted">expires {formatDate(share.expiresAt)}</span>
                {share.planId !== planId ? <Badge>other plan</Badge> : null}
              </span>
              <IconButton
                label={`Revoke link ${share.tokenPrefix}`}
                size="small"
                onClick={() =>
                  revoke.mutate(
                    { projectId, shareId: share.id },
                    {
                      onSuccess: () => toast('Link revoked.'),
                      onError: (error) => toast(describeError(error), 'error'),
                    },
                  )
                }
              >
                <Trash2 size={14} aria-hidden="true" />
              </IconButton>
            </li>
          ))}
        </ul>
      ) : (
        <p className="faint small">No active links.</p>
      )}

      <Dialog
        open={open}
        onOpenChange={setOpen}
        title={created ? 'Link created' : 'Create a share link'}
        description={
          created
            ? 'Copy it now — for your security the full link is only shown once.'
            : 'Choose how long the link should work.'
        }
        actions={
          created ? (
            <Button onClick={() => setOpen(false)}>Done</Button>
          ) : (
            <Button
              loading={create.isPending}
              onClick={() =>
                create.mutate(
                  { projectId, expiresInDays: days, ...(planId ? { planId } : {}) },
                  {
                    onSuccess: setCreated,
                    onError: (error) => toast(describeError(error), 'error'),
                  },
                )
              }
            >
              Create link
            </Button>
          )
        }
      >
        {created ? (
          <div className="stack" style={{ gap: 'var(--space-2)' }}>
            <div className="row">
              <Input
                readOnly
                value={url}
                aria-label="Share link"
                mono
                onFocus={(event) => event.target.select()}
              />
              <Button
                variant="secondary"
                icon={
                  copied ? (
                    <Check size={16} aria-hidden="true" />
                  ) : (
                    <Copy size={16} aria-hidden="true" />
                  )
                }
                onClick={() => void copy()}
              >
                {copied ? 'Copied' : 'Copy'}
              </Button>
            </div>
            <Alert tone="neutral">
              Expires {formatDate(created.expiresAt, { dateStyle: 'medium', timeStyle: 'short' })}.
            </Alert>
          </div>
        ) : (
          <Field label="Expires after">
            <FieldSelect value={days} onChange={(event) => setDays(Number(event.target.value))}>
              <option value={1}>1 day</option>
              <option value={7}>7 days</option>
              <option value={30}>30 days</option>
            </FieldSelect>
          </Field>
        )}
      </Dialog>
    </section>
  );
}
