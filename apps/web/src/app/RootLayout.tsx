import { useEffect, useState } from 'react';
import { Link, NavLink, Outlet, useLocation } from 'react-router';
import { Boxes, WifiOff } from 'lucide-react';
import { useSession } from '../api/session';
import { useApplyPreferences } from './preferences';
import styles from './RootLayout.module.css';

function useOnlineStatus() {
  const [online, setOnline] = useState(() =>
    typeof navigator === 'undefined' ? true : navigator.onLine,
  );
  useEffect(() => {
    const up = () => setOnline(true);
    const down = () => setOnline(false);
    window.addEventListener('online', up);
    window.addEventListener('offline', down);
    return () => {
      window.removeEventListener('online', up);
      window.removeEventListener('offline', down);
    };
  }, []);
  return online;
}

export function formatDate(
  value: string | null | undefined,
  options: Intl.DateTimeFormatOptions = { dateStyle: 'medium' },
) {
  if (!value) return '';
  return new Intl.DateTimeFormat(undefined, options).format(new Date(value));
}

function SessionStatus() {
  const session = useSession();
  if (session.isPending) return <span className={styles.session} aria-live="polite" />;
  const data = session.data;
  if (!data || data.kind === 'anonymous') {
    return (
      <Link className={styles.session} to="/account">
        Sign in
      </Link>
    );
  }
  if (data.kind === 'user') {
    return (
      <Link className={styles.session} to="/account" title={data.user?.email ?? ''}>
        <span className={styles.sessionDot} data-kind="user" aria-hidden="true" />
        <span className={styles.sessionText}>{data.user?.email}</span>
      </Link>
    );
  }
  return (
    <Link className={styles.session} to="/account">
      <span className={styles.sessionDot} data-kind="guest" aria-hidden="true" />
      <span className={styles.sessionText}>
        Guest · kept until {formatDate(data.guest?.expiresAt)}
      </span>
    </Link>
  );
}

export function RootLayout() {
  useApplyPreferences();
  const online = useOnlineStatus();
  const location = useLocation();
  const immersive = /^\/(s\/|projects\/[^/]+\/(load|print))/.test(location.pathname);

  return (
    <>
      <a className="skip-link" href="#main">
        Skip to main content
      </a>
      {!online ? (
        <div className={styles.offline} role="status">
          <WifiOff size={16} aria-hidden="true" /> You are offline. Changes cannot be saved until
          the connection returns.
        </div>
      ) : null}
      {!immersive ? (
        <header className={`${styles.header} no-print`}>
          <Link className={styles.brand} to="/">
            <Boxes size={22} aria-hidden="true" />
            <span>MoveStack</span>
          </Link>
          <nav aria-label="Primary">
            <ul className={styles.nav}>
              <li>
                <NavLink
                  to="/projects"
                  className={({ isActive }) => (isActive ? styles.active : undefined)}
                >
                  Projects
                </NavLink>
              </li>
              <li>
                <NavLink
                  to="/settings"
                  className={({ isActive }) => (isActive ? styles.active : undefined)}
                >
                  Settings
                </NavLink>
              </li>
              <li>
                <SessionStatus />
              </li>
              <li>
                <Link to="/start" className={styles.cta}>
                  Start planning
                </Link>
              </li>
            </ul>
          </nav>
        </header>
      ) : null}
      <main id="main" tabIndex={-1} className={styles.main}>
        <Outlet />
      </main>
    </>
  );
}
