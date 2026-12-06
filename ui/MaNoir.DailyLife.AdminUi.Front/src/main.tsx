import { StrictMode, useContext, useEffect, useState } from 'react';
import type * as React from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes, UNSAFE_NavigationContext, useLocation, useNavigate } from 'react-router-dom';
import {
  Card,
  DefaultAdminShell,
  DomainSwitcher,
  PageHeader,
  SettingsDomainButton,
  SidebarNav,
  StatusPill,
  useAdminNavigationDomains,
} from '@manoir-app/core-admin-ui-kit';
import { getTodaySummary, type DayPart, type TodaySummary } from './api';
import { getRouterBasePath } from './runtimeConfig';
import { Icon, MoonIcon, SunIcon, type IconKind } from './icons';
import { useShellPreferences } from './shellPreferences';
import '@manoir-app/core-admin-ui-kit/styles.css';
import './app.css';

// The application domain these pages are declared in (DailyLifePluginDescriptorProvider).
const DAILY_LIFE_DOMAIN_ID = 'today';

type PageId = 'home';

// Paths are relative to the router basename (the public prefix, /today once deployed).
// Keep them in sync with the relativePath values of manoir.plugin.yaml and DailyLifePluginDescriptorProvider.
const pages: Record<PageId, { path: string; title: string }> = {
  home: { path: '/home', title: "Aujourd'hui" },
};

const sections: { id: string; title: string; icon: IconKind; page: PageId }[] = [
  { id: 'today', title: "Aujourd'hui", icon: 'today', page: 'home' },
];

const greetings: Record<DayPart, string> = {
  night: 'Bonne nuit',
  morning: 'Bonjour',
  afternoon: 'Bon après-midi',
  evening: 'Bonsoir',
};

function getBrowserDayPart(date: Date): DayPart {
  const hours = date.getHours();
  if (hours < 6 || hours >= 22) {
    return 'night';
  }

  return hours < 12 ? 'morning' : hours < 18 ? 'afternoon' : 'evening';
}

function formatLongDate(isoDate: string | undefined) {
  // The server gives the installation's date; until it answers, the browser's.
  const date = isoDate ? new Date(`${isoDate}T12:00:00`) : new Date();
  const formatted = new Intl.DateTimeFormat('fr-FR', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric' }).format(date);
  return formatted.charAt(0).toUpperCase() + formatted.slice(1);
}

function UpcomingCard({ detail, title }: { detail: string; title: string }) {
  return (
    <Card className="dl-summary-card">
      <div className="dl-summary-label">{title}</div>
      <div className="dl-summary-detail">{detail}</div>
    </Card>
  );
}

function HomePage() {
  const [apiState, setApiState] = useState<'checking' | 'online' | 'offline'>('checking');
  const [summary, setSummary] = useState<TodaySummary | null>(null);

  useEffect(() => {
    const controller = new AbortController();

    getTodaySummary(controller.signal)
      .then((loadedSummary) => {
        setSummary(loadedSummary);
        setApiState('online');
      })
      .catch((error: unknown) => {
        if (error instanceof DOMException && error.name === 'AbortError') {
          return;
        }

        setApiState('offline');
      });

    return () => controller.abort();
  }, []);

  const apiStatusLabel = apiState === 'checking' ? 'Vérification…' : apiState === 'online' ? 'En ligne' : 'Hors ligne';
  const apiStatusTone = apiState === 'online' ? 'success' : apiState === 'offline' ? 'danger' : 'neutral';
  const dayPart = summary?.dayPart ?? getBrowserDayPart(new Date());

  return (
    <div className="dl-page">
      <PageHeader
        actions={<StatusPill tone={apiStatusTone}>{apiStatusLabel}</StatusPill>}
        description={formatLongDate(summary?.date)}
        title={greetings[dayPart]}
        variant="page"
      />

      <section className="dl-summary-grid" aria-label="Votre journée">
        <UpcomingCard detail="Vos rendez-vous du jour apparaîtront ici." title="Agenda" />
        <UpcomingCard detail="Ce qu'il reste à faire aujourd'hui apparaîtra ici." title="À faire" />
        <UpcomingCard detail="Les alertes de la maison apparaîtront ici." title="Maison" />
        <UpcomingCard detail="Les repas prévus apparaîtront ici." title="Repas" />
      </section>
    </div>
  );
}

function RoutedApp() {
  const location = useLocation();
  const navigate = useNavigate();
  const { theme, setTheme, sidebarCollapsed, setSidebarCollapsed } = useShellPreferences();
  // The same domains and settings gear as the Core Admin UI, loaded from the Core with the shared session.
  const { domains } = useAdminNavigationDomains();

  const { basename } = useContext(UNSAFE_NavigationContext);

  // Link targets must carry the router basename (the module's public prefix), or following them leaves the module.
  const toHref = (path: string) => (basename === '/' ? path : `${basename.replace(/\/+$/, '')}${path}`);

  const navigateInternally = (path: string) => (event: React.MouseEvent<HTMLElement>) => {
    event.preventDefault();
    navigate(path);
  };

  const sidebarSections = [{
    id: 'sections',
    items: sections.map((section) => {
      const path = pages[section.page].path;
      return {
        id: section.id,
        label: section.title,
        icon: <Icon kind={section.icon} />,
        active: location.pathname === path,
        href: toHref(path),
        onClick: navigateInternally(path),
      };
    }),
  }];

  return (
    <DefaultAdminShell
      className="dl-admin-shell"
      contentPadding="compact"
      logoutLabel="Se déconnecter"
      navigationAriaLabel="Navigation principale"
      navigationItems={[]}
      onLogout={() => undefined}
      onSidebarCollapsedChange={setSidebarCollapsed}
      serverLabel="Serveur courant"
      serverMeta="MaNoir 0.1.0"
      serverName="Espace principal"
      serverStatus="En ligne"
      serverStatusTone="success"
      sidebarBrand="MaNoir"
      sidebarCollapsed={sidebarCollapsed}
      sidebarEyebrow="Espace authentifié"
      sidebarFooterActions={(
        <button
          aria-label="Changer de thème"
          className="dl-icon-action"
          onClick={() => setTheme((current) => (current === 'dark' ? 'light' : 'dark'))}
          title="Changer de thème"
          type="button"
        >
          {theme === 'dark' ? <SunIcon /> : <MoonIcon />}
        </button>
      )}
      sidebarNavigation={<SidebarNav aria-label="Navigation principale" className="dl-sidebar-nav" collapsed={sidebarCollapsed} sections={sidebarSections} />}
      sidebarToggleLabel="Réduire ou agrandir le menu"
      topBarActions={<SettingsDomainButton domains={domains} />}
      topBarBrand="MaNoir"
      topBarLogo="M"
      topBarNavigation={<DomainSwitcher activeDomainId={DAILY_LIFE_DOMAIN_ID} domains={domains} />}
      userLabel="Administrateur"
      userValue="Michael"
    >
      <Routes>
        <Route element={<HomePage />} path={pages.home.path} />
        <Route element={<Navigate replace to={pages.home.path} />} path="*" />
      </Routes>
    </DefaultAdminShell>
  );
}

function App() {
  return <BrowserRouter basename={getRouterBasePath()}><RoutedApp /></BrowserRouter>;
}

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
