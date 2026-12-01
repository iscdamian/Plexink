import { useSearchParams } from 'react-router';
import { PageHeader, Spinner, Notice } from '@/components/ui/primitives';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { cn } from '@/lib/cn';
import { useProfile } from '../hooks';
import { CalendarSection } from './CalendarSection';
import { HoursSection } from './HoursSection';
import { LocationsSection } from './LocationsSection';
import { LookSection } from './LookSection';
import { PortfolioSection } from './PortfolioSection';
import { ProfileSection, PublicLinkSection } from './ProfileSection';
import { ServicesSection } from './ServicesSection';

const TABS = ['profile', 'look', 'locations', 'hours', 'services', 'calendar', 'portfolio', 'publicLink'] as const;
type Tab = (typeof TABS)[number];

export default function SettingsPage() {
  const { t } = useT();
  const [params, setParams] = useSearchParams();
  const tab: Tab = (TABS as readonly string[]).includes(params.get('tab') ?? '') ? (params.get('tab') as Tab) : 'profile';
  const profile = useProfile();

  return (
    <div>
      <PageHeader title={t.settings.title} />
      <nav aria-label={t.settings.title} className="no-scrollbar -mx-4 mb-5 overflow-x-auto px-4 sm:mx-0 sm:px-0">
        <ul className="flex gap-1.5">
          {TABS.map((key) => (
            <li key={key}>
              <button
                type="button"
                aria-current={tab === key ? 'page' : undefined}
                onClick={() => setParams({ tab: key }, { replace: true })}
                className={cn(
                  'min-h-11 whitespace-nowrap rounded-full border px-4 text-sm font-medium transition',
                  tab === key ? 'border-accent bg-accent text-accent-fg' : 'border-line bg-surface text-muted hover:text-fg',
                )}
              >
                {t.settings[key]}
              </button>
            </li>
          ))}
        </ul>
      </nav>
      {profile.isPending ? (
        <Spinner />
      ) : profile.isError ? (
        <Notice tone="danger">{errorMessage(profile.error, t)}</Notice>
      ) : (
        <div className="max-w-3xl">
          {tab === 'profile' && <ProfileSection profile={profile.data} />}
          {tab === 'look' && <LookSection profile={profile.data} />}
          {tab === 'locations' && <LocationsSection profile={profile.data} />}
          {tab === 'hours' && <HoursSection />}
          {tab === 'services' && <ServicesSection profile={profile.data} />}
          {tab === 'calendar' && <CalendarSection profile={profile.data} />}
          {tab === 'portfolio' && <PortfolioSection />}
          {tab === 'publicLink' && <PublicLinkSection profile={profile.data} />}
        </div>
      )}
    </div>
  );
}
