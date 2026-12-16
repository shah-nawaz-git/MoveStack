import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router';
import { describeError, isApiError } from '../api/http';
import {
  useChangePassword,
  useClaimGuestProjects,
  useDeleteAccount,
  useLogin,
  useLogout,
  useRegister,
  useSession,
} from '../api/session';
import {
  Alert,
  Button,
  Card,
  ConfirmDialog,
  Field,
  FieldInput,
  Tabs,
  TabsContent,
  TabsList,
  TabsTrigger,
  useToast,
} from '../components/ui';
import { formatDate } from '../lib/format';

function CredentialsForm({ mode }: { mode: 'login' | 'register' }) {
  const login = useLogin();
  const register = useRegister();
  const mutation = mode === 'login' ? login : register;
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const toast = useToast();
  const error = mutation.error;
  const fieldErrors = isApiError(error) ? error.fieldErrors : {};

  const submit = (event: FormEvent) => {
    event.preventDefault();
    mutation.mutate(
      { email: email.trim(), password },
      {
        onSuccess: () =>
          toast(mode === 'login' ? 'Signed in.' : 'Account created and signed in.', 'success'),
      },
    );
  };

  return (
    <form
      className="stack"
      onSubmit={submit}
      noValidate
      aria-describedby={error ? `${mode}-error` : undefined}
    >
      <Field label="Email" required error={fieldErrors['email']?.[0]}>
        <FieldInput
          type="email"
          autoComplete="email"
          value={email}
          onChange={(e) => setEmail(e.target.value)}
          required
        />
      </Field>
      <Field
        label="Password"
        required
        hint={
          mode === 'register'
            ? 'At least 10 characters. Use a passphrase you do not use elsewhere.'
            : undefined
        }
        error={fieldErrors['password']?.[0]}
      >
        <FieldInput
          type="password"
          autoComplete={mode === 'login' ? 'current-password' : 'new-password'}
          value={password}
          onChange={(e) => setPassword(e.target.value)}
          required
          minLength={mode === 'register' ? 10 : undefined}
        />
      </Field>
      {error && Object.keys(fieldErrors).length === 0 ? (
        <Alert tone="danger" role="alert">
          <span id={`${mode}-error`}>{describeError(error)}</span>
        </Alert>
      ) : null}
      <div className="row">
        <Button type="submit" loading={mutation.isPending}>
          {mode === 'login' ? 'Sign in' : 'Create account'}
        </Button>
      </div>
    </form>
  );
}

function PasswordForm() {
  const change = useChangePassword();
  const toast = useToast();
  const [current, setCurrent] = useState('');
  const [next, setNext] = useState('');
  const fieldErrors = isApiError(change.error) ? change.error.fieldErrors : {};
  return (
    <form
      className="stack"
      onSubmit={(event) => {
        event.preventDefault();
        change.mutate(
          { currentPassword: current, newPassword: next },
          {
            onSuccess: () => {
              toast('Password changed.', 'success');
              setCurrent('');
              setNext('');
            },
          },
        );
      }}
    >
      <Field label="Current password" required>
        <FieldInput
          type="password"
          autoComplete="current-password"
          value={current}
          onChange={(e) => setCurrent(e.target.value)}
          required
        />
      </Field>
      <Field
        label="New password"
        required
        hint="At least 10 characters."
        error={fieldErrors['newPassword']?.[0]}
      >
        <FieldInput
          type="password"
          autoComplete="new-password"
          value={next}
          onChange={(e) => setNext(e.target.value)}
          required
          minLength={10}
        />
      </Field>
      {change.error && !fieldErrors['newPassword'] ? (
        <Alert tone="danger" role="alert">
          {describeError(change.error)}
        </Alert>
      ) : null}
      <div className="row">
        <Button type="submit" variant="secondary" loading={change.isPending}>
          Change password
        </Button>
      </div>
    </form>
  );
}

export default function AccountPage() {
  const session = useSession();
  const logout = useLogout();
  const claim = useClaimGuestProjects();
  const remove = useDeleteAccount();
  const toast = useToast();
  const navigate = useNavigate();
  const [confirmDelete, setConfirmDelete] = useState(false);
  const data = session.data;

  return (
    <div className="page-narrow stack" style={{ gap: 'var(--space-6)' }}>
      <div>
        <p className="eyebrow">Account</p>
        <h1>{data?.kind === 'user' ? 'Your account' : 'Sign in or keep going as a guest'}</h1>
        <p className="lede">
          Accounts are optional. Guests can do everything; an account simply keeps projects beyond
          the 30-day guest window and lets you open them from another browser.
        </p>
      </div>

      {data?.kind === 'user' ? (
        <>
          <Card>
            <h2>Signed in</h2>
            <p>
              <span className="muted">Email</span> <span className="mono">{data.user?.email}</span>
            </p>
            <p className="muted small">Member since {formatDate(data.user?.createdAt)}</p>
            <div className="row">
              <Button
                variant="secondary"
                onClick={() => logout.mutate(undefined, { onSuccess: () => toast('Signed out.') })}
                loading={logout.isPending}
              >
                Sign out
              </Button>
            </div>
          </Card>

          {data.guest ? (
            <Card>
              <h2>Guest projects on this browser</h2>
              <p className="muted small">
                Projects you made here before signing in are still attached to the guest session.
                Move them to your account so they do not expire on{' '}
                {formatDate(data.guest.expiresAt)}. This is safe to repeat.
              </p>
              <div className="row">
                <Button
                  onClick={() =>
                    claim.mutate(undefined, {
                      onSuccess: ({ claimed }) =>
                        toast(
                          claimed === 0
                            ? 'No guest projects were waiting.'
                            : `Moved ${claimed} project${claimed === 1 ? '' : 's'} to your account.`,
                          'success',
                        ),
                    })
                  }
                  loading={claim.isPending}
                >
                  Claim guest projects
                </Button>
              </div>
            </Card>
          ) : null}

          <Card>
            <h2>Password</h2>
            <p className="muted small">
              There is no email delivery in this version, so passwords cannot be reset by email.
              Keep yours somewhere safe.
            </p>
            <PasswordForm />
          </Card>

          <Card>
            <h2>Delete account</h2>
            <p className="muted small">
              Deletes your account and every project, plan and share link it owns. This cannot be
              undone.
            </p>
            <div className="row">
              <Button variant="danger" onClick={() => setConfirmDelete(true)}>
                Delete my account
              </Button>
            </div>
            <ConfirmDialog
              open={confirmDelete}
              onOpenChange={setConfirmDelete}
              title="Delete your account?"
              description="All projects, plans, checklists and share links owned by this account will be removed permanently."
              confirmLabel="Delete everything"
              busy={remove.isPending}
              onConfirm={() =>
                remove.mutate(undefined, {
                  onSuccess: () => {
                    setConfirmDelete(false);
                    toast('Account deleted.');
                    void navigate('/');
                  },
                })
              }
            />
          </Card>
        </>
      ) : (
        <>
          {data?.kind === 'guest' ? (
            <Alert tone="neutral">
              You are a guest. Your projects are kept until {formatDate(data.guest?.expiresAt)} and
              extend every time you come back. Sign in or create an account below to claim them
              permanently.
            </Alert>
          ) : null}
          <Card>
            <Tabs defaultValue="login">
              <TabsList ariaLabel="Account action">
                <TabsTrigger value="login">Sign in</TabsTrigger>
                <TabsTrigger value="register">Create account</TabsTrigger>
              </TabsList>
              <TabsContent value="login">
                <div style={{ paddingTop: 'var(--space-4)' }}>
                  <CredentialsForm mode="login" />
                </div>
              </TabsContent>
              <TabsContent value="register">
                <div style={{ paddingTop: 'var(--space-4)' }}>
                  <CredentialsForm mode="register" />
                </div>
              </TabsContent>
            </Tabs>
          </Card>
          <p className="muted small">
            Passwords are stored hashed with ASP.NET Core Identity. No emails are sent, so there is
            no password reset in this version.
          </p>
        </>
      )}
    </div>
  );
}
