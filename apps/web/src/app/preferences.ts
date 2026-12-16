import { useEffect } from 'react';
import { create } from 'zustand';
import { persist } from 'zustand/middleware';
import type { UnitSystem } from '../api/types';

export type ThemePreference = 'dark' | 'light' | 'system';
export type MotionPreference = 'system' | 'reduced' | 'full';
export type RendererPreference = 'auto' | '2d';

interface PreferencesState {
  theme: ThemePreference;
  motion: MotionPreference;
  units: UnitSystem;
  renderer: RendererPreference;
  showLabels: boolean;
  setTheme: (theme: ThemePreference) => void;
  setMotion: (motion: MotionPreference) => void;
  setUnits: (units: UnitSystem) => void;
  setRenderer: (renderer: RendererPreference) => void;
  setShowLabels: (show: boolean) => void;
}

/** Display preferences only — no identifiers or secrets are ever stored in localStorage. */
export const usePreferences = create<PreferencesState>()(
  persist(
    (set) => ({
      theme: 'dark',
      motion: 'system',
      units: 'metric',
      renderer: 'auto',
      showLabels: false,
      setTheme: (theme) => set({ theme }),
      setMotion: (motion) => set({ motion }),
      setUnits: (units) => set({ units }),
      setRenderer: (renderer) => set({ renderer }),
      setShowLabels: (showLabels) => set({ showLabels }),
    }),
    { name: 'movestack.preferences', version: 1 },
  ),
);

export function resolveTheme(theme: ThemePreference): 'dark' | 'light' {
  if (theme !== 'system') return theme;
  return typeof window !== 'undefined' &&
    window.matchMedia?.('(prefers-color-scheme: light)').matches
    ? 'light'
    : 'dark';
}

/** True when animations should be replaced by static steps. */
export function useReducedMotion(): boolean {
  const motion = usePreferences((state) => state.motion);
  if (motion === 'reduced') return true;
  if (motion === 'full') return false;
  return (
    typeof window !== 'undefined' &&
    Boolean(window.matchMedia?.('(prefers-reduced-motion: reduce)').matches)
  );
}

/** Mirrors preferences onto <html data-theme data-motion> so CSS can react. */
export function useApplyPreferences(): void {
  const theme = usePreferences((state) => state.theme);
  const motion = usePreferences((state) => state.motion);
  useEffect(() => {
    const root = document.documentElement;
    const apply = () => root.setAttribute('data-theme', resolveTheme(theme));
    apply();
    const media = window.matchMedia?.('(prefers-color-scheme: light)');
    media?.addEventListener('change', apply);
    return () => media?.removeEventListener('change', apply);
  }, [theme]);
  useEffect(() => {
    const root = document.documentElement;
    if (motion === 'system') root.removeAttribute('data-motion');
    else root.setAttribute('data-motion', motion);
  }, [motion]);
}
