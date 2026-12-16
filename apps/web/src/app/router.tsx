import { lazy, Suspense, type ReactNode } from 'react';
import {
  createBrowserRouter,
  isRouteErrorResponse,
  useRouteError,
  type RouteObject,
} from 'react-router';
import { Button, Spinner } from '../components/ui';
import { RootLayout } from './RootLayout';

const LandingPage = lazy(() => import('../pages/LandingPage'));
const StartWizardPage = lazy(() => import('../pages/StartWizardPage'));
const ProjectsPage = lazy(() => import('../pages/ProjectsPage'));
const ProjectWorkspacePage = lazy(() => import('../pages/ProjectWorkspacePage'));
const LoadingDayPage = lazy(() => import('../pages/LoadingDayPage'));
const PrintPage = lazy(() => import('../pages/PrintPage'));
const SharedPlanPage = lazy(() => import('../pages/SharedPlanPage'));
const AccountPage = lazy(() => import('../pages/AccountPage'));
const SettingsPage = lazy(() => import('../pages/SettingsPage'));
const NotFoundPage = lazy(() => import('../pages/NotFoundPage'));

function PageFallback() {
  return (
    <div className="page" aria-busy="true">
      <Spinner label="Loading page" />
    </div>
  );
}

function RouteErrorPage() {
  const error = useRouteError();
  const notFound = isRouteErrorResponse(error) && error.status === 404;
  return (
    <div className="page-narrow stack">
      <p className="eyebrow">{notFound ? 'Not found' : 'Something broke'}</p>
      <h1>{notFound ? 'Page not found' : 'This page could not be shown'}</h1>
      <p className="lede">
        {notFound
          ? 'The address may be wrong, or the project it points to may have been removed.'
          : 'Your work is saved on the server. Reload to continue; if this keeps happening, the browser console has details.'}
      </p>
      <div className="row">
        <Button onClick={() => window.location.reload()}>Reload</Button>
        <Button variant="secondary" onClick={() => window.location.assign('/')}>
          Go to the start
        </Button>
      </div>
    </div>
  );
}

const page = (element: ReactNode) => <Suspense fallback={<PageFallback />}>{element}</Suspense>;

export const routes: RouteObject[] = [
  {
    path: '/',
    element: <RootLayout />,
    errorElement: <RouteErrorPage />,
    children: [
      { index: true, element: page(<LandingPage />) },
      { path: 'start', element: page(<StartWizardPage />) },
      { path: 'projects', element: page(<ProjectsPage />) },
      { path: 'projects/:id', element: page(<ProjectWorkspacePage />) },
      { path: 'projects/:id/load', element: page(<LoadingDayPage />) },
      { path: 'projects/:id/print', element: page(<PrintPage />) },
      { path: 's/:token', element: page(<SharedPlanPage />) },
      { path: 'account', element: page(<AccountPage />) },
      { path: 'settings', element: page(<SettingsPage />) },
      { path: '*', element: page(<NotFoundPage />) },
    ],
  },
];

export const router = createBrowserRouter(routes);
