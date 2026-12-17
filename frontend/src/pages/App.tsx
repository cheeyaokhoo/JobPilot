import { Navigate, Route, Routes } from 'react-router-dom'
import { AuthProvider } from '../auth/AuthContext'
import { DEFAULT_SIGNED_IN_PATH, RedirectIfAuthenticated, RequireAdmin, RequireAuth } from '../auth/RouteGuards'
import { PersonalJobsScope } from '../myJobs/PersonalJobsContext'
import { lazy, Suspense } from 'react'
import DailyDigestPage from './DailyDigestPage'
import JobExplorerPage from './JobExplorerPage'
import LoginPage from './LoginPage'
import MyJobsPage from './MyJobsPage'
import RecommendationsPage from './RecommendationsPage'
import RegisterPage from './RegisterPage'

function pageLoadError() {
  return { default: () => <p role="alert">This page could not load. Please reload to try again.</p> }
}

const AdminDashboardPage = lazy(() => import('./AdminDashboardPage').catch(pageLoadError))
const SearchProfilePage = lazy(() => import('./SearchProfilePage').catch(pageLoadError))
const CommuteSettingsPage = lazy(() => import('./CommuteSettingsPage').catch(pageLoadError))
const CompanyPage = lazy(() => import('./CompanyPage').catch(pageLoadError))
// Development-only synthetic route-preview demonstration; removed from production builds.
const RoutePreviewDemoPage = import.meta.env.DEV ? lazy(() => import('../commute/preview/RoutePreviewDemoPage').catch(pageLoadError)) : null

export default function App() {
  return (
    <AuthProvider>
      <AppRoutes />
    </AuthProvider>
  )
}

export function AppRoutes() {
  return (
    <Routes>
      <Route element={<RedirectIfAuthenticated />}>
        <Route path="/login" element={<LoginPage />} />
        <Route path="/register" element={<RegisterPage />} />
      </Route>
      <Route element={<RequireAuth />}>
        <Route element={<PersonalJobsScope />}>
          <Route path="/" element={<Navigate to={DEFAULT_SIGNED_IN_PATH} replace />} />
          <Route path="/daily-digest" element={<DailyDigestPage />} />
          <Route path="/jobs" element={<JobExplorerPage />} />
          <Route path="/recommendations" element={<RecommendationsPage />} />
          <Route path="/my-jobs" element={<MyJobsPage />} />
          <Route path="/search-profile" element={<Suspense fallback={<p role="status">Loading page…</p>}><SearchProfilePage /></Suspense>} />
          <Route path="/companies/:companyId" element={<Suspense fallback={<p role="status">Loading page…</p>}><CompanyPage /></Suspense>} />
          <Route path="/commute-settings" element={<Suspense fallback={<p role="status">Loading page…</p>}><CommuteSettingsPage /></Suspense>} />
          {RoutePreviewDemoPage && (
            <Route path="/dev/route-preview-demo" element={<Suspense fallback={<p role="status">Loading page…</p>}><RoutePreviewDemoPage /></Suspense>} />
          )}
          <Route element={<RequireAdmin />}>
            <Route path="/admin" element={<Suspense fallback={<p role="status">Loading page…</p>}><AdminDashboardPage /></Suspense>} />
          </Route>
        </Route>
      </Route>
      <Route path="*" element={<Navigate to="/" replace />} />
    </Routes>
  )
}
