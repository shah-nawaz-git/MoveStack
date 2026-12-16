import { useRef, useState } from 'react';
import { Link, useNavigate } from 'react-router';
import { Copy, Download, Plus, Trash2, Upload } from 'lucide-react';
import { describeError } from '../api/http';
import { exportUrl } from '../api/planning';
import {
  useDeleteProject,
  useDuplicateProject,
  useImportProject,
  useLoadDemo,
  useProjects,
} from '../api/projects';
import type { ProjectSummary } from '../api/types';
import {
  Alert,
  Badge,
  Button,
  Card,
  ConfirmDialog,
  EmptyState,
  IconButton,
  LinkButton,
  Skeleton,
  useToast,
} from '../components/ui';
import { formatDate, pluralize } from '../lib/format';
import styles from './ProjectsPage.module.css';

function ProjectCard({
  project,
  onDuplicate,
  onDelete,
  busy,
}: {
  project: ProjectSummary;
  onDuplicate: () => void;
  onDelete: () => void;
  busy: boolean;
}) {
  return (
    <Card as="li" interactive className={styles.card}>
      <div className="row-between">
        <h3 className={styles.title}>
          <Link to={`/projects/${project.id}`}>{project.name}</Link>
        </h3>
        {project.hasSelectedPlan ? (
          <Badge tone="success">Plan ready</Badge>
        ) : (
          <Badge>No plan yet</Badge>
        )}
      </div>
      <p className="muted small">{project.cargoSpaceName}</p>
      <p className="small">
        {pluralize(project.itemTypeCount, 'kind')} · {pluralize(project.totalInstances, 'piece')}
      </p>
      <p className="faint small">
        Updated {formatDate(project.updatedAt, { dateStyle: 'medium', timeStyle: 'short' })}
        {project.guestExpiresAt
          ? ` · Saved as guest — kept until ${formatDate(project.guestExpiresAt)}`
          : ''}
      </p>
      <div className={styles.actions}>
        <LinkButton to={`/projects/${project.id}`} size="small">
          Open
        </LinkButton>
        <IconButton label={`Duplicate ${project.name}`} onClick={onDuplicate} disabled={busy}>
          <Copy size={16} aria-hidden="true" />
        </IconButton>
        <a
          className={styles.iconLink}
          href={exportUrl(project.id)}
          download
          aria-label={`Download ${project.name} as JSON`}
          title="Download JSON backup"
        >
          <Download size={16} aria-hidden="true" />
        </a>
        <IconButton label={`Delete ${project.name}`} onClick={onDelete} disabled={busy}>
          <Trash2 size={16} aria-hidden="true" />
        </IconButton>
      </div>
    </Card>
  );
}

export default function ProjectsPage() {
  const [page, setPage] = useState(1);
  const projects = useProjects(page);
  const duplicate = useDuplicateProject();
  const remove = useDeleteProject();
  const importProject = useImportProject();
  const loadDemo = useLoadDemo();
  const toast = useToast();
  const navigate = useNavigate();
  const [deleting, setDeleting] = useState<ProjectSummary | null>(null);
  const fileInput = useRef<HTMLInputElement>(null);
  const unauthorized =
    projects.isError && 'status' in projects.error && projects.error.status === 401;

  const onImportFile = async (file: File) => {
    if (file.size > 512 * 1024) {
      toast('Backups are limited to 512 KB.', 'error');
      return;
    }
    try {
      const document: unknown = JSON.parse(await file.text());
      const created = await importProject.mutateAsync({ document });
      toast(`Imported “${created.name}”.`, 'success');
      void navigate(`/projects/${created.id}`);
    } catch (error) {
      toast(
        error instanceof SyntaxError ? 'That file is not valid JSON.' : describeError(error),
        'error',
      );
    }
  };

  return (
    <div className="page">
      <div className="page-header">
        <div>
          <p className="eyebrow">Projects</p>
          <h1>Your moves</h1>
        </div>
        <div className="row">
          <input
            ref={fileInput}
            type="file"
            accept="application/json,.json"
            className="visually-hidden"
            aria-label="Import a MoveStack JSON backup"
            onChange={(event) => {
              const file = event.target.files?.[0];
              if (file) void onImportFile(file);
              event.target.value = '';
            }}
          />
          <Button
            variant="secondary"
            icon={<Upload size={16} aria-hidden="true" />}
            onClick={() => fileInput.current?.click()}
            loading={importProject.isPending}
          >
            Import backup
          </Button>
          <LinkButton to="/start" icon={<Plus size={16} aria-hidden="true" />}>
            New project
          </LinkButton>
        </div>
      </div>

      {projects.isPending ? (
        <ul className={styles.grid} aria-busy="true" aria-label="Loading projects">
          {[0, 1, 2].map((index) => (
            <li key={index}>
              <Skeleton height={160} />
            </li>
          ))}
        </ul>
      ) : unauthorized ? (
        <EmptyState
          title="Nothing here yet"
          action={
            <div className="row">
              <LinkButton to="/start">Start planning</LinkButton>
              <Button
                variant="secondary"
                onClick={() =>
                  loadDemo.mutate(undefined, {
                    onSuccess: ({ project }) => void navigate(`/projects/${project.id}?tab=plans`),
                  })
                }
                loading={loadDemo.isPending}
              >
                Load the demo move
              </Button>
            </div>
          }
        >
          Projects you create as a guest are saved in this browser's session for 30 days. Start a
          plan or load the sample “studio apartment into a medium van” project to look around.
        </EmptyState>
      ) : projects.isError ? (
        <Alert tone="danger" title="Projects could not be loaded">
          {describeError(projects.error)}{' '}
          <Button variant="secondary" size="small" onClick={() => void projects.refetch()}>
            Try again
          </Button>
        </Alert>
      ) : projects.data.items.length === 0 ? (
        <EmptyState
          title="No projects yet"
          action={
            <div className="row">
              <LinkButton to="/start">Start planning</LinkButton>
              <Button
                variant="secondary"
                onClick={() =>
                  loadDemo.mutate(undefined, {
                    onSuccess: ({ project }) => void navigate(`/projects/${project.id}?tab=plans`),
                  })
                }
                loading={loadDemo.isPending}
              >
                Load the demo move
              </Button>
            </div>
          }
        >
          Describe your space and items, and MoveStack will work out how to load them.
        </EmptyState>
      ) : (
        <>
          <ul className={styles.grid} aria-label="Projects">
            {projects.data.items.map((project) => (
              <ProjectCard
                key={project.id}
                project={project}
                busy={duplicate.isPending || remove.isPending}
                onDuplicate={() =>
                  duplicate.mutate(project.id, {
                    onSuccess: (copy) => toast(`Duplicated as “${copy.name}”.`, 'success'),
                    onError: (error) => toast(describeError(error), 'error'),
                  })
                }
                onDelete={() => setDeleting(project)}
              />
            ))}
          </ul>
          {projects.data.totalCount > projects.data.pageSize ? (
            <nav className={styles.pagination} aria-label="Pagination">
              <Button
                variant="secondary"
                size="small"
                disabled={page === 1}
                onClick={() => setPage((current) => current - 1)}
              >
                Previous
              </Button>
              <span className="muted small">
                Page {page} of {Math.ceil(projects.data.totalCount / projects.data.pageSize)}
              </span>
              <Button
                variant="secondary"
                size="small"
                disabled={page * projects.data.pageSize >= projects.data.totalCount}
                onClick={() => setPage((current) => current + 1)}
              >
                Next
              </Button>
            </nav>
          ) : null}
        </>
      )}

      <ConfirmDialog
        open={deleting !== null}
        onOpenChange={(open) => {
          if (!open) setDeleting(null);
        }}
        title={deleting ? `Delete “${deleting.name}”?` : 'Delete project'}
        description="The project, its plans, checklists and share links are removed permanently. Download a JSON backup first if you might want it back."
        confirmLabel="Delete project"
        busy={remove.isPending}
        onConfirm={() => {
          if (!deleting) return;
          remove.mutate(deleting.id, {
            onSuccess: () => {
              toast(`Deleted “${deleting.name}”.`);
              setDeleting(null);
            },
            onError: (error) => toast(describeError(error), 'error'),
          });
        }}
      />
    </div>
  );
}
