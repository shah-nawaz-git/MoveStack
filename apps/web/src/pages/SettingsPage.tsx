import { Link } from 'react-router';
import { useSession } from '../api/session';
import {
  usePreferences,
  type MotionPreference,
  type RendererPreference,
  type ThemePreference,
} from '../app/preferences';
import { Card, RadioCards } from '../components/ui';
import type { UnitSystem } from '../api/types';

export default function SettingsPage() {
  const prefs = usePreferences();
  const session = useSession();

  return (
    <div className="page-narrow stack" style={{ gap: 'var(--space-6)' }}>
      <div>
        <p className="eyebrow">Settings</p>
        <h1>Display and account</h1>
        <p className="lede">
          These preferences live in this browser only. Nothing here is sent to the server.
        </p>
      </div>

      <Card>
        <h2>Units</h2>
        <p className="muted small">
          Measurements are stored exactly in millimetres and grams; this only changes how they are
          shown and entered. New projects start with this preference.
        </p>
        <RadioCards
          ariaLabel="Unit system"
          value={prefs.units}
          onValueChange={(value) => prefs.setUnits(value as UnitSystem)}
          items={[
            { value: 'metric', label: 'Metric', description: 'centimetres, metres, kilograms' },
            {
              value: 'imperial',
              label: 'Imperial',
              description: 'inches, feet and inches, pounds',
            },
          ]}
        />
      </Card>

      <Card>
        <h2>Theme</h2>
        <RadioCards
          ariaLabel="Theme"
          value={prefs.theme}
          onValueChange={(value) => prefs.setTheme(value as ThemePreference)}
          items={[
            { value: 'dark', label: 'Dark', description: 'Graphite surfaces (default)' },
            { value: 'light', label: 'Light', description: 'High-contrast light surfaces' },
            { value: 'system', label: 'System', description: 'Follow the operating system' },
          ]}
        />
      </Card>

      <Card>
        <h2>Motion</h2>
        <p className="muted small">
          Reduced motion replaces the loading animation with a static step-by-step mode and disables
          transitions.
        </p>
        <RadioCards
          ariaLabel="Motion"
          value={prefs.motion}
          onValueChange={(value) => prefs.setMotion(value as MotionPreference)}
          items={[
            {
              value: 'system',
              label: 'System',
              description: 'Respect the operating-system setting',
            },
            { value: 'reduced', label: 'Reduced', description: 'Static steps, no animation' },
            { value: 'full', label: 'Full', description: 'Always animate' },
          ]}
        />
      </Card>

      <Card>
        <h2>3D rendering</h2>
        <p className="muted small">
          The 2D plan view is always available for screens without WebGL. Force it here if the 3D
          view is slow on this device.
        </p>
        <RadioCards
          ariaLabel="Plan renderer"
          value={prefs.renderer}
          onValueChange={(value) => prefs.setRenderer(value as RendererPreference)}
          items={[
            { value: 'auto', label: 'Automatic', description: '3D when WebGL is available' },
            { value: '2d', label: 'Always 2D', description: 'Top and side views only' },
          ]}
        />
      </Card>

      <Card>
        <h2>Account and data</h2>
        {session.data?.kind === 'user' ? (
          <p className="muted small">
            Password changes, claiming guest projects and deleting your account live on the{' '}
            <Link to="/account">account page</Link>.
          </p>
        ) : (
          <p className="muted small">
            You are working {session.data?.kind === 'guest' ? 'as a guest' : 'without a session'}.
            Guest projects are kept for 30 days after your last visit.{' '}
            <Link to="/account">Create an account</Link> to keep them longer; project deletion is
            available from each project card.
          </p>
        )}
      </Card>
    </div>
  );
}
