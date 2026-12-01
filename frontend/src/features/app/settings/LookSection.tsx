import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Check } from 'lucide-react';
import { useState } from 'react';
import { Button, Card, Notice, SectionTitle, Segmented, Spinner, Textarea } from '@/components/ui/primitives';
import { ArtistPortfolio } from '@/features/public/ArtistPage';
import { api } from '@/lib/api/api';
import { THEME_KEYS, type ArtistProfile, type PublicArtist, type ThemeKey } from '@/lib/api/types';
import { cn } from '@/lib/cn';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';
import { useSaveProfile } from './ProfileSection';

export function LookSection({ profile }: { profile: ArtistProfile }) {
  const { t } = useT();
  const qc = useQueryClient();
  const saveProfile = useSaveProfile();
  const [theme, setTheme] = useState<ThemeKey>(profile.themeKey);
  const [css, setCss] = useState(profile.customCssDraft ?? '');
  const [previewMode, setPreviewMode] = useState<'published' | 'draft'>('draft');
  const publicArtist = useQuery({ queryKey: ['public', 'artist', profile.slug], queryFn: () => api.publicArtist(profile.slug) });

  const afterCss = (published: boolean) => (res: { draft?: string; published?: string; entitled: boolean }) => {
    qc.setQueryData<ArtistProfile>(keys.profile, (p) => (p ? { ...p, customCssDraft: res.draft, customCssPublished: res.published } : p));
    if (res.draft !== undefined) setCss(res.draft);
    showToast({ title: published ? t.settings.published : t.common.saved, variant: 'success' });
  };
  const saveDraft = useMutation({ mutationFn: () => api.saveCssDraft(css), onSuccess: afterCss(false) });
  const publish = useMutation({
    mutationFn: async () => {
      await api.saveCssDraft(css);
      return api.publishCss();
    },
    onSuccess: afterCss(true),
  });
  const cssError = saveDraft.error ?? publish.error;

  const previewArtist: PublicArtist = publicArtist.data
    ? { ...publicArtist.data, themeKey: theme }
    : {
        slug: profile.slug,
        displayName: profile.displayName,
        bio: profile.bio,
        instagramHandle: profile.instagramHandle,
        country: profile.country,
        currency: profile.currency,
        language: profile.language,
        themeKey: theme,
        acceptingRequests: profile.acceptingRequests,
        portfolio: [],
        services: [],
        locations: [],
        trips: [],
      };
  const previewCss = previewMode === 'draft' ? css : (profile.customCssPublished ?? '');

  return (
    <div className="flex flex-col gap-5">
      <Card as="section">
        <SectionTitle
          actions={
            theme !== profile.themeKey && (
              <Button size="sm" loading={saveProfile.isPending} onClick={() => saveProfile.mutate({ themeKey: theme })}>
                {t.common.save}
              </Button>
            )
          }
        >
          {t.settings.theme}
        </SectionTitle>
        <div role="radiogroup" aria-label={t.settings.theme} className="grid grid-cols-2 gap-2 sm:grid-cols-5">
          {THEME_KEYS.map((key) => (
            <button
              key={key}
              type="button"
              role="radio"
              aria-checked={theme === key}
              onClick={() => setTheme(key)}
              data-theme={key}
              className={cn(
                'relative flex min-h-20 flex-col justify-between overflow-hidden rounded-xl border-2 bg-bg p-2.5 text-left text-fg transition',
                theme === key ? 'border-accent ring-2 ring-accent/30' : 'border-line',
              )}
            >
              <span className="font-display text-sm font-bold">{t.enums.themes[key]}</span>
              <span className="flex gap-1">
                <span className="h-4 w-4 rounded-full bg-accent" />
                <span className="h-4 w-4 rounded-full border border-line bg-surface" />
                <span className="h-4 w-4 rounded-full bg-fg" />
              </span>
              {theme === key && <Check className="absolute right-2 top-2 h-4 w-4 text-accent" aria-hidden />}
            </button>
          ))}
        </div>
        {saveProfile.error && (
          <Notice tone="danger" className="mt-3">
            {errorMessage(saveProfile.error, t)}
          </Notice>
        )}
      </Card>

      <Card as="section">
        <SectionTitle>{t.settings.customCss}</SectionTitle>
        {profile.customCssEntitled ? (
          <div className="flex flex-col gap-3">
            <Textarea
              label={t.settings.customCss}
              hint={t.settings.customCssHint}
              value={css}
              onChange={(e) => setCss(e.target.value)}
              rows={8}
              spellCheck={false}
              className="font-mono text-xs"
              maxLength={20000}
            />
            {cssError && <Notice tone="danger">{errorMessage(cssError, t)}</Notice>}
            <div className="flex flex-wrap justify-end gap-2">
              <Button variant="outline" loading={saveDraft.isPending} disabled={publish.isPending} onClick={() => saveDraft.mutate()}>
                {t.settings.saveDraft}
              </Button>
              <Button loading={publish.isPending} disabled={saveDraft.isPending} onClick={() => publish.mutate()}>
                {t.settings.publish}
              </Button>
            </div>
          </div>
        ) : (
          <Notice>{t.settings.cssNotEnabled}</Notice>
        )}
      </Card>

      <section aria-label={t.settings.preview}>
        <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
          <h2 className="text-lg font-semibold tracking-tight">{t.settings.preview}</h2>
          {profile.customCssEntitled && (
            <Segmented
              label={t.settings.preview}
              value={previewMode}
              onChange={setPreviewMode}
              options={[
                { value: 'draft', label: t.settings.previewDraft },
                { value: 'published', label: t.settings.published },
              ]}
            />
          )}
        </div>
        <div className="max-h-[70vh] overflow-y-auto rounded-card border border-line">
          {publicArtist.isPending ? (
            <Spinner />
          ) : (
            <div inert>
              <ArtistPortfolio artist={previewArtist} customCss={profile.customCssEntitled ? previewCss : undefined} preview />
            </div>
          )}
        </div>
      </section>
    </div>
  );
}
