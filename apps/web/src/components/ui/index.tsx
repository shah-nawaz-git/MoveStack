import {
  createContext,
  forwardRef,
  useCallback,
  useContext,
  useId,
  useMemo,
  useRef,
  useState,
  type ButtonHTMLAttributes,
  type InputHTMLAttributes,
  type ReactNode,
  type SelectHTMLAttributes,
  type TextareaHTMLAttributes,
} from 'react';
import * as DialogPrimitive from '@radix-ui/react-dialog';
import * as RadioGroup from '@radix-ui/react-radio-group';
import * as SwitchPrimitive from '@radix-ui/react-switch';
import * as TabsPrimitive from '@radix-ui/react-tabs';
import { Link, type LinkProps } from 'react-router';
import { X } from 'lucide-react';
import styles from './ui.module.css';

const cx = (...classes: Array<string | false | null | undefined>) =>
  classes.filter(Boolean).join(' ');

/* ---------- Buttons ---------- */

export interface ButtonProps extends ButtonHTMLAttributes<HTMLButtonElement> {
  variant?: 'primary' | 'secondary' | 'ghost' | 'danger' | undefined;
  size?: 'small' | 'medium' | 'large' | undefined;
  loading?: boolean | undefined;
  icon?: ReactNode | undefined;
}

export const Button = forwardRef<HTMLButtonElement, ButtonProps>(function Button(
  {
    variant = 'primary',
    size = 'medium',
    loading = false,
    icon,
    children,
    className,
    disabled,
    type = 'button',
    ...props
  },
  ref,
) {
  return (
    <button
      ref={ref}
      type={type}
      className={cx(styles.button, styles[variant], size !== 'medium' && styles[size], className)}
      disabled={disabled || loading}
      aria-busy={loading || undefined}
      {...props}
    >
      {loading ? <Spinner /> : icon}
      {children}
    </button>
  );
});

export interface IconButtonProps extends Omit<ButtonProps, 'children' | 'icon'> {
  label: string;
  children: ReactNode;
}

export const IconButton = forwardRef<HTMLButtonElement, IconButtonProps>(function IconButton(
  { label, children, className, variant = 'ghost', ...props },
  ref,
) {
  return (
    <Button
      ref={ref}
      variant={variant}
      aria-label={label}
      title={label}
      className={cx(styles.iconOnly, className)}
      {...props}
    >
      {children}
    </Button>
  );
});

/** A router link that looks like a button (navigation, not an action). */
export function LinkButton({
  to,
  variant = 'primary',
  size = 'medium',
  icon,
  children,
  className,
  ...props
}: LinkProps & {
  variant?: ButtonProps['variant'];
  size?: ButtonProps['size'];
  icon?: ReactNode;
  className?: string;
}) {
  return (
    <Link
      to={to}
      className={cx(styles.button, styles[variant], size !== 'medium' && styles[size], className)}
      {...props}
    >
      {icon}
      {children}
    </Link>
  );
}

export function Spinner({ label }: { label?: string }) {
  return (
    <span role={label ? 'status' : undefined} aria-label={label}>
      <span className={styles.spinner} aria-hidden="true" />
    </span>
  );
}

/* ---------- Inputs & fields ---------- */

export interface InputProps extends InputHTMLAttributes<HTMLInputElement> {
  mono?: boolean;
}

export const Input = forwardRef<HTMLInputElement, InputProps>(function Input(
  { className, mono, ...props },
  ref,
) {
  return (
    <input ref={ref} className={cx(styles.input, mono && styles.mono, className)} {...props} />
  );
});

export const Textarea = forwardRef<
  HTMLTextAreaElement,
  TextareaHTMLAttributes<HTMLTextAreaElement>
>(function Textarea({ className, ...props }, ref) {
  return <textarea ref={ref} className={cx(styles.textarea, className)} {...props} />;
});

export const Select = forwardRef<HTMLSelectElement, SelectHTMLAttributes<HTMLSelectElement>>(
  function Select({ className, children, ...props }, ref) {
    return (
      <select ref={ref} className={cx(styles.select, className)} {...props}>
        {children}
      </select>
    );
  },
);

/** Input with an attached unit selector (e.g. `45 | cm`). */
export function InputGroup({ children }: { children: ReactNode }) {
  return <div className={styles.inputGroup}>{children}</div>;
}

interface FieldContextValue {
  id: string;
  describedBy: string | undefined;
  invalid: boolean;
}

const FieldContext = createContext<FieldContextValue | null>(null);

export function useFieldProps() {
  const field = useContext(FieldContext);
  if (!field) return {};
  return {
    id: field.id,
    'aria-describedby': field.describedBy,
    'aria-invalid': field.invalid || undefined,
  } as const;
}

export interface FieldProps {
  label: ReactNode;
  hint?: ReactNode | undefined;
  error?: string | undefined;
  required?: boolean | undefined;
  children: ReactNode;
  className?: string | undefined;
}

/** Labelled form field. Children call `useFieldProps()` (or use `FieldInput`) to pick up ids. */
export function Field({ label, hint, error, required, children, className }: FieldProps) {
  const id = useId();
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = error ? `${id}-error` : undefined;
  const value = useMemo<FieldContextValue>(
    () => ({
      id,
      describedBy: [hintId, errorId].filter(Boolean).join(' ') || undefined,
      invalid: Boolean(error),
    }),
    [id, hintId, errorId, error],
  );
  return (
    <div className={cx(styles.field, className)}>
      <label className={styles.label} htmlFor={id}>
        {label}
        {required ? <span aria-hidden="true"> *</span> : null}
      </label>
      <FieldContext.Provider value={value}>{children}</FieldContext.Provider>
      {hint ? (
        <span id={hintId} className={styles.hint}>
          {hint}
        </span>
      ) : null}
      {error ? (
        <span id={errorId} className={styles.error} role="alert">
          {error}
        </span>
      ) : null}
    </div>
  );
}

export const FieldInput = forwardRef<HTMLInputElement, InputProps>(function FieldInput(props, ref) {
  return <Input ref={ref} {...useFieldProps()} {...props} />;
});

export const FieldSelect = forwardRef<HTMLSelectElement, SelectHTMLAttributes<HTMLSelectElement>>(
  function FieldSelect(props, ref) {
    return <Select ref={ref} {...useFieldProps()} {...props} />;
  },
);

export const FieldTextarea = forwardRef<
  HTMLTextAreaElement,
  TextareaHTMLAttributes<HTMLTextAreaElement>
>(function FieldTextarea(props, ref) {
  return <Textarea ref={ref} {...useFieldProps()} {...props} />;
});

/* ---------- Switch ---------- */

export interface SwitchProps {
  checked: boolean;
  onCheckedChange: (checked: boolean) => void;
  label: ReactNode;
  hint?: ReactNode;
  disabled?: boolean;
}

export function Switch({ checked, onCheckedChange, label, hint, disabled }: SwitchProps) {
  const id = useId();
  return (
    <div className={styles.switchRow}>
      <div className={styles.field}>
        <label className={styles.label} htmlFor={id}>
          {label}
        </label>
        {hint ? <span className={styles.hint}>{hint}</span> : null}
      </div>
      <SwitchPrimitive.Root
        id={id}
        className={styles.switch}
        checked={checked}
        onCheckedChange={onCheckedChange}
        disabled={disabled}
      >
        <SwitchPrimitive.Thumb className={styles.thumb} />
      </SwitchPrimitive.Root>
    </div>
  );
}

/* ---------- Radio cards ---------- */

export interface RadioCardItem {
  value: string;
  label: ReactNode;
  description?: ReactNode;
}

export function RadioCards({
  value,
  onValueChange,
  items,
  ariaLabel,
}: {
  value: string;
  onValueChange: (value: string) => void;
  items: RadioCardItem[];
  ariaLabel: string;
}) {
  return (
    <RadioGroup.Root
      className={styles.radioGroup}
      value={value}
      onValueChange={onValueChange}
      aria-label={ariaLabel}
    >
      {items.map((item) => (
        <RadioGroup.Item key={item.value} className={styles.radioItem} value={item.value}>
          <strong>{item.label}</strong>
          {item.description ? <span className={styles.hint}>{item.description}</span> : null}
        </RadioGroup.Item>
      ))}
    </RadioGroup.Root>
  );
}

/* ---------- Dialogs ---------- */

export interface DialogProps {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: ReactNode;
  children: ReactNode;
  actions?: ReactNode;
}

export function Dialog({ open, onOpenChange, title, description, children, actions }: DialogProps) {
  // Controlled dialogs have no Radix Trigger, so remember the opener ourselves and return focus to it.
  // onOpenAutoFocus fires before focus moves into the dialog, so activeElement is still the opener.
  const opener = useRef<HTMLElement | null>(null);
  return (
    <DialogPrimitive.Root open={open} onOpenChange={onOpenChange}>
      <DialogPrimitive.Portal>
        <DialogPrimitive.Overlay className={styles.dialogOverlay} />
        <DialogPrimitive.Content
          className={styles.dialog}
          onOpenAutoFocus={() => {
            opener.current = document.activeElement as HTMLElement | null;
          }}
          onCloseAutoFocus={(event) => {
            event.preventDefault();
            opener.current?.focus();
          }}
        >
          <div className="row-between">
            <DialogPrimitive.Title asChild>
              <h3>{title}</h3>
            </DialogPrimitive.Title>
            <DialogPrimitive.Close asChild>
              <IconButton label="Close" size="small">
                <X size={16} aria-hidden="true" />
              </IconButton>
            </DialogPrimitive.Close>
          </div>
          {description ? (
            <DialogPrimitive.Description className={styles.hint}>
              {description}
            </DialogPrimitive.Description>
          ) : (
            <DialogPrimitive.Description className="visually-hidden">
              {title}
            </DialogPrimitive.Description>
          )}
          {children}
          {actions ? <div className={styles.dialogActions}>{actions}</div> : null}
        </DialogPrimitive.Content>
      </DialogPrimitive.Portal>
    </DialogPrimitive.Root>
  );
}

export function ConfirmDialog({
  open,
  onOpenChange,
  title,
  description,
  confirmLabel,
  onConfirm,
  busy,
  destructive = true,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description: ReactNode;
  confirmLabel: string;
  onConfirm: () => void;
  busy?: boolean | undefined;
  destructive?: boolean | undefined;
}) {
  return (
    <Dialog
      open={open}
      onOpenChange={onOpenChange}
      title={title}
      description={description}
      actions={
        <>
          <Button variant="secondary" onClick={() => onOpenChange(false)}>
            Cancel
          </Button>
          <Button variant={destructive ? 'danger' : 'primary'} onClick={onConfirm} loading={busy}>
            {confirmLabel}
          </Button>
        </>
      }
    >
      <span />
    </Dialog>
  );
}

/* ---------- Tabs ---------- */

export const Tabs = TabsPrimitive.Root;
export const TabsContent = TabsPrimitive.Content;

export function TabsList({ children, ariaLabel }: { children: ReactNode; ariaLabel: string }) {
  return (
    <TabsPrimitive.List className={styles.tabsList} aria-label={ariaLabel}>
      {children}
    </TabsPrimitive.List>
  );
}

export function TabsTrigger({
  value,
  children,
  disabled,
}: {
  value: string;
  children: ReactNode;
  disabled?: boolean;
}) {
  return (
    <TabsPrimitive.Trigger className={styles.tab} value={value} disabled={disabled}>
      {children}
    </TabsPrimitive.Trigger>
  );
}

/* ---------- Cards, badges, meters ---------- */

export function Card({
  children,
  className,
  interactive,
  selected,
  as: Component = 'section',
}: {
  children: ReactNode;
  className?: string | undefined;
  interactive?: boolean | undefined;
  selected?: boolean | undefined;
  as?: 'section' | 'article' | 'div' | 'li' | undefined;
}) {
  return (
    <Component
      className={cx(
        styles.card,
        interactive && styles.cardInteractive,
        selected && styles.cardSelected,
        className,
      )}
      data-selected={selected || undefined}
    >
      {children}
    </Component>
  );
}

export type BadgeTone = 'neutral' | 'accent' | 'success' | 'warning' | 'danger';

export function Badge({ children, tone = 'neutral' }: { children: ReactNode; tone?: BadgeTone }) {
  const toneClass = {
    neutral: styles.badgeNeutral,
    accent: styles.badgeAccent,
    success: styles.badgeSuccess,
    warning: styles.badgeWarning,
    danger: styles.badgeDanger,
  }[tone];
  return <span className={cx(styles.badge, toneClass)}>{children}</span>;
}

export function Meter({
  value,
  label,
  detail,
  max = 1,
}: {
  value: number;
  label: string;
  detail?: ReactNode;
  max?: number;
}) {
  const ratio = max === 0 ? 0 : value / max;
  const percent = Math.round(ratio * 100);
  const tone = ratio > 1 ? styles.meterDanger : ratio > 0.9 ? styles.meterWarning : undefined;
  return (
    <div className={cx(styles.meter, tone)}>
      <div className={styles.meterHeader}>
        <span>{label}</span>
        <span className="mono">{detail ?? `${percent}%`}</span>
      </div>
      <div
        className={styles.meterTrack}
        role="meter"
        aria-label={label}
        aria-valuenow={Math.min(percent, 100)}
        aria-valuemin={0}
        aria-valuemax={100}
        aria-valuetext={`${percent}%`}
      >
        <div
          className={styles.meterFill}
          style={{ width: `${Math.min(100, Math.max(0, percent))}%` }}
        />
      </div>
    </div>
  );
}

export function EmptyState({
  title,
  children,
  action,
}: {
  title: string;
  children?: ReactNode;
  action?: ReactNode;
}) {
  return (
    <div className={styles.empty}>
      <h3>{title}</h3>
      {children ? <p className="muted">{children}</p> : null}
      {action}
    </div>
  );
}

export function Alert({
  tone = 'neutral',
  title,
  children,
  role,
}: {
  tone?: 'neutral' | 'warning' | 'danger' | 'success';
  title?: ReactNode;
  children: ReactNode;
  role?: 'alert' | 'status';
}) {
  const toneClass = {
    neutral: undefined,
    warning: styles.alertWarning,
    danger: styles.alertDanger,
    success: styles.alertSuccess,
  }[tone];
  return (
    <div className={cx(styles.alert, toneClass)} role={role}>
      <div className="stack" style={{ gap: 'var(--space-1)' }}>
        {title ? <strong>{title}</strong> : null}
        <div>{children}</div>
      </div>
    </div>
  );
}

export function Kbd({ children }: { children: ReactNode }) {
  return <kbd className={styles.kbd}>{children}</kbd>;
}

export function Skeleton({
  height = 16,
  width = '100%',
}: {
  height?: number | string;
  width?: number | string;
}) {
  return <div className={styles.skeleton} style={{ height, width }} aria-hidden="true" />;
}

export function ColorDot({ color }: { color: string }) {
  return <span className={styles.colorDot} style={{ background: color }} aria-hidden="true" />;
}

/* ---------- Toasts ---------- */

interface Toast {
  id: number;
  message: string;
  tone: 'info' | 'error' | 'success';
}

interface ToastApi {
  toast: (message: string, tone?: Toast['tone']) => void;
}

const ToastContext = createContext<ToastApi>({ toast: () => undefined });

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const toast = useCallback((message: string, tone: Toast['tone'] = 'info') => {
    const id = Date.now() + Math.random();
    setToasts((current) => [...current.slice(-3), { id, message, tone }]);
    window.setTimeout(() => setToasts((current) => current.filter((item) => item.id !== id)), 6000);
  }, []);
  const api = useMemo(() => ({ toast }), [toast]);
  return (
    <ToastContext.Provider value={api}>
      {children}
      <div className={styles.toastRegion} aria-live="polite" aria-atomic="false">
        {toasts.map((item) => (
          <div
            key={item.id}
            className={cx(
              styles.toast,
              item.tone === 'error' && styles.toastError,
              item.tone === 'success' && styles.toastSuccess,
            )}
            role={item.tone === 'error' ? 'alert' : 'status'}
          >
            <span>{item.message}</span>
            <IconButton
              label="Dismiss"
              size="small"
              onClick={() =>
                setToasts((current) => current.filter((candidate) => candidate.id !== item.id))
              }
            >
              <X size={14} aria-hidden="true" />
            </IconButton>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export function useToast() {
  return useContext(ToastContext).toast;
}
