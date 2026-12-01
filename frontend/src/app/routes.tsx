import { lazy, Suspense, type ReactNode } from 'react';
import { createBrowserRouter, Navigate, Outlet, useRouteError } from 'react-router';
import { Button, ButtonLink, Spinner } from '@/components/ui/primitives';
import { useT } from '@/lib/i18n/I18nProvider';
import { LandingPage } from '@/features/landing/LandingPage';
import { NotFoundPage } from '@/components/layout/NotFoundPage';

const SignInPage = lazy(() => import('@/features/auth/SignInPage'));
const VerifyPage = lazy(() => import('@/features/auth/VerifyPage'));
const ArtistPage = lazy(() => import('@/features/public/ArtistPage'));
const BookingPage = lazy(() => import('@/features/public/BookingPage'));
const IntakePage = lazy(() => import('@/features/public/IntakePage'));
const PortalPage = lazy(() => import('@/features/portal/PortalPage'));
const AppLayout = lazy(() => import('@/features/app/AppLayout'));
const AgendaPage = lazy(() => import('@/features/app/agenda/AgendaPage'));
const RequestsPage = lazy(() => import('@/features/app/requests/RequestsPage'));
const RequestDetailPage = lazy(() => import('@/features/app/requests/RequestDetailPage'));
const ProjectPage = lazy(() => import('@/features/app/projects/ProjectPage'));
const SettingsPage = lazy(() => import('@/features/app/settings/SettingsPage'));

function RouteErrorBoundary() {
  const error = useRouteError();
  const { t } = useT();
  if (import.meta.env.DEV) console.error(error);
  return (
    <div className="mx-auto flex max-w-md flex-col items-center gap-4 px-5 py-20 text-center">
      <p className="text-lg font-semibold">{t.errors.boundary}</p>
      <div className="flex gap-2">
        <Button onClick={() => window.location.reload()}>{t.errors.reload}</Button>
        <ButtonLink to="/" variant="ghost">
          {t.common.backHome}
        </ButtonLink>
      </div>
    </div>
  );
}

const page = (node: ReactNode) => <Suspense fallback={<Spinner />}>{node}</Suspense>;

export const router = createBrowserRouter([
  {
    element: <Outlet />,
    errorElement: <RouteErrorBoundary />,
    children: [
      { index: true, element: <LandingPage /> },
      { path: 'signin', element: page(<SignInPage />) },
      { path: 'auth/verify', element: page(<VerifyPage />) },
      { path: 'c/:token', element: page(<PortalPage />) },
      {
        path: 'app',
        element: page(<AppLayout />),
        children: [
          { index: true, element: <Navigate to="agenda" replace /> },
          { path: 'agenda', element: page(<AgendaPage />) },
          { path: 'requests', element: page(<RequestsPage />) },
          { path: 'requests/:id', element: page(<RequestDetailPage />) },
          { path: 'projects/:id', element: page(<ProjectPage />) },
          { path: 'settings', element: page(<SettingsPage />) },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
      { path: ':slug', element: page(<ArtistPage />) },
      { path: ':slug/book', element: page(<BookingPage />) },
      { path: ':slug/request', element: page(<IntakePage />) },
      { path: '*', element: <NotFoundPage /> },
    ],
  },
]);
