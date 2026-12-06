import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { BrowserRouter, Navigate, Route, Routes, UNSAFE_NavigationContext, useLocation, useNavigate } from 'react-router-dom';
import { useContext } from 'react';
import type * as React from 'react';
import {
  Card,
  DefaultAdminShell,
  DomainSwitcher,
  InlineTabs,
  PageHeader,
  SettingsDomainButton,
  SidebarNav,
  buildDomainSectionNavigation,
  useAdminNavigationDomain,
  useAdminNavigationDomains,
} from '@manoir-app/core-admin-ui-kit';
import { getRouterBasePath } from './runtimeConfig';
import { Icon, MoonIcon, SunIcon } from './icons';
import { useShellPreferences } from './shellPreferences';
import '@manoir-app/core-admin-ui-kit/styles.css';
import './app.css';

// The application domain these pages are declared in (DailyLifePluginDescriptorProvider).
const DAILYLIFE_DOMAIN_ID = 'today';

// Paths are relative to the router basename (the public prefix, /today once deployed).
// Keep them in sync with the relativePath values of manoir.plugin.yaml and DailyLifePluginDescriptorProvider.
const HOME_PATH = '/home';

const upcoming = [
  { title: 'À faire aujourd’hui', detail: 'Vos tâches et rappels du jour apparaîtront ici.' },
  { title: 'Rendez-vous', detail: 'Les rendez-vous et activités de la journée apparaîtront ici.' },
  { title: 'Au programme de la maison', detail: 'Poubelles, ménage et autres événements récurrents apparaîtront ici.' },
];

function formatToday() {
  const text = new Intl.DateTimeFormat('fr-FR', { weekday: 'long', day: 'numeric', month: 'long' }).format(new Date());
  return text.charAt(0).toUpperCase() + text.slice(1);
}

function HomePage() {
  return (
    <div className="dl-page">
      <PageHeader description={formatToday()} title="Aujourd’hui" variant="page" />

      <section className="dl-card-grid" aria-label="Le programme du jour">
        {upcoming.map((item) => (
          <Card className="dl-card" key={item.title}>
            <div className="dl-card-title">{item.title}</div>
            <div className="dl-card-detail">{item.detail}</div>
          </Card>
        ))}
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

  // The menu is the one of the domain, shared with the other modules; the local entry only stands in when the Core is unreachable.
  const domainMenu = useAdminNavigationDomain(DAILYLIFE_DOMAIN_ID);
  const domainNavigation = buildDomainSectionNavigation(domainMenu.sections, {
    currentPath: toHref(location.pathname),
    modulePathPrefix: basename === '/' ? '' : basename,
    navigate,
    iconFor: () => <Icon kind="today" />,
  });
  const sidebarSections = [{
    id: 'sections',
    items: domainNavigation.entries.length > 0
      ? domainNavigation.entries
      : [{
          id: 'today',
          label: 'Aujourd’hui',
          icon: <Icon kind="today" />,
          active: location.pathname === HOME_PATH,
          href: toHref(HOME_PATH),
          onClick: navigateInternally(HOME_PATH),
        }],
  }];
  const tabs = domainNavigation.tabs.map((tab) => ({ id: tab.id, label: tab.label, href: tab.href, onSelect: tab.onClick }));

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
      topBarNavigation={<DomainSwitcher activeDomainId={DAILYLIFE_DOMAIN_ID} domains={domains} />}
      userLabel="Administrateur"
      userValue="Michael"
    >
      {tabs.length > 1 ? (
        <div className="dl-section-tabs">
          <InlineTabs
            aria-label="Sections"
            items={tabs}
            onValueChange={() => {}}
            value={domainNavigation.tabs.find((tab) => tab.active)?.id ?? ''}
            variant="pill"
          />
        </div>
      ) : null}
      <Routes>
        <Route element={<Navigate replace to={HOME_PATH} />} path="/" />
        <Route element={<HomePage />} path={HOME_PATH} />
        <Route element={<Navigate replace to={HOME_PATH} />} path="*" />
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
