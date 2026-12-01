import { useMutation, useQueryClient } from '@tanstack/react-query';
import { Copy, ExternalLink, Share2 } from 'lucide-react';
import { useState } from 'react';
import { ME_KEY } from '@/app/auth';
import { Button, Card, Input, Notice, Select, Switch, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { ArtistProfile, Language, UpdateProfileRequest } from '@/lib/api/types';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { copyText, shareOrCopy } from '@/lib/share';
import { timeZoneOptions } from '@/lib/timezones';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';

export function useSaveProfile() {
  const { t } = useT();
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (body: UpdateProfileRequest) => api.updateProfile(body),
    onSuccess: (p) => {
      qc.setQueryData(keys.profile, p);
      void qc.invalidateQueries({ queryKey: ME_KEY });
      showToast({ title: t.common.saved, variant: 'success' });
    },
  });
}

export function ProfileSection({ profile }: { profile: ArtistProfile }) {
  const { t } = useT();
  const save = useSaveProfile();
  const [form, setForm] = useState({
    displayName: profile.displayName,
    slug: profile.slug,
    bio: profile.bio ?? '',
    instagramHandle: profile.instagramHandle ?? '',
    country: profile.country,
    currency: profile.currency,
    timeZone: profile.timeZone,
    language: profile.language,
    declineNotifyDelayMinutes: String(profile.declineNotifyDelayMinutes),
    approvalHoldHours: String(profile.approvalHoldHours),
    slotStepMinutes: String(profile.slotStepMinutes),
    acceptingRequests: profile.acceptingRequests,
  });
  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => setForm((f) => ({ ...f, [k]: v }));
  const err = (f: string) => fieldError(save.error, f);

  return (
    <Card as="section">
      <form
        className="grid gap-4 sm:grid-cols-2"
        onSubmit={(e) => {
          e.preventDefault();
          save.mutate({
            displayName: form.displayName.trim(),
            slug: form.slug.trim().toLowerCase(),
            bio: form.bio.trim(),
            instagramHandle: form.instagramHandle.trim().replace(/^@/, ''),
            country: form.country,
            currency: form.currency,
            timeZone: form.timeZone,
            language: form.language,
            declineNotifyDelayMinutes: Number(form.declineNotifyDelayMinutes),
            approvalHoldHours: Number(form.approvalHoldHours),
            slotStepMinutes: Number(form.slotStepMinutes),
            acceptingRequests: form.acceptingRequests,
          });
        }}
      >
        <Input label={t.settings.displayName} value={form.displayName} onChange={(e) => set('displayName', e.target.value)} error={err('displayName')} required />
        <Input
          label={t.settings.slug}
          value={form.slug}
          onChange={(e) => set('slug', e.target.value)}
          error={err('slug')}
          hint={`${window.location.host}/${form.slug || '…'}`}
          autoCapitalize="none"
          spellCheck={false}
          required
        />
        <Textarea label={t.settings.bio} value={form.bio} onChange={(e) => set('bio', e.target.value)} error={err('bio')} rows={4} maxLength={2000} wrapperClassName="sm:col-span-2" />
        <Input label={t.settings.instagram} value={form.instagramHandle} onChange={(e) => set('instagramHandle', e.target.value)} error={err('instagramHandle')} placeholder="@" autoCapitalize="none" />
        <Select label={t.settings.language} value={form.language} onChange={(e) => set('language', e.target.value as Language)}>
          <option value="En">{t.common.english}</option>
          <option value="Es">{t.common.spanish}</option>
        </Select>
        <Select label={t.settings.country} value={form.country} onChange={(e) => set('country', e.target.value)} error={err('country')}>
          <option value="US">{t.onboarding.us}</option>
          <option value="MX">{t.onboarding.mx}</option>
        </Select>
        <Select label={t.settings.currency} value={form.currency} onChange={(e) => set('currency', e.target.value)} error={err('currency')}>
          <option value="USD">USD</option>
          <option value="MXN">MXN</option>
        </Select>
        <Select label={t.settings.timeZone} value={form.timeZone} onChange={(e) => set('timeZone', e.target.value)} error={err('timeZone')} wrapperClassName="sm:col-span-2">
          {timeZoneOptions(form.timeZone).map((tz) => (
            <option key={tz} value={tz}>
              {tz.replace(/_/g, ' ')}
            </option>
          ))}
        </Select>
        <Input
          type="number"
          min={0}
          max={1440}
          label={t.settings.declineDelay}
          hint={t.settings.declineDelayHint}
          value={form.declineNotifyDelayMinutes}
          onChange={(e) => set('declineNotifyDelayMinutes', e.target.value)}
          error={err('declineNotifyDelayMinutes')}
        />
        <Input
          type="number"
          min={1}
          max={168}
          label={t.settings.holdHours}
          hint={t.settings.holdHoursHint}
          value={form.approvalHoldHours}
          onChange={(e) => set('approvalHoldHours', e.target.value)}
          error={err('approvalHoldHours')}
        />
        <Select label={t.settings.slotStep} value={form.slotStepMinutes} onChange={(e) => set('slotStepMinutes', e.target.value)} error={err('slotStepMinutes')}>
          {[15, 30, 60].map((n) => (
            <option key={n} value={n}>
              {t.common.minutes(n)}
            </option>
          ))}
        </Select>
        <div className="flex items-end">
          <Switch label={t.settings.accepting} checked={form.acceptingRequests} onChange={(v) => set('acceptingRequests', v)} />
        </div>
        {save.error && (
          <Notice tone="danger" className="sm:col-span-2">
            {errorMessage(save.error, t)}
          </Notice>
        )}
        <div className="flex justify-end sm:col-span-2">
          <Button type="submit" loading={save.isPending}>
            {t.common.save}
          </Button>
        </div>
      </form>
    </Card>
  );
}

export function PublicLinkSection({ profile }: { profile: ArtistProfile }) {
  const { t } = useT();
  const base = `${window.location.origin}/${profile.slug}`;
  const links = [
    { label: t.settings.publicLink, url: base },
    { label: t.settings.bookLink, url: `${base}/book` },
    { label: t.settings.requestLink, url: `${base}/request` },
  ];
  return (
    <Card as="section">
      <p className="mb-4 text-sm text-muted">{t.settings.publicLinkHint}</p>
      <ul className="flex flex-col gap-3">
        {links.map((l) => (
          <li key={l.url} className="flex flex-col gap-2 rounded-xl border border-line p-3 sm:flex-row sm:items-center sm:justify-between">
            <div className="min-w-0">
              <p className="text-xs text-muted">{l.label}</p>
              <p className="truncate font-mono text-sm">{l.url}</p>
            </div>
            <div className="flex shrink-0 gap-1">
              <Button size="sm" variant="outline" onClick={() => void copyText(l.url, t.common.copied)}>
                <Copy className="h-4 w-4" aria-hidden />
                {t.settings.copyLink}
              </Button>
              {typeof navigator.share === 'function' && (
                <Button size="icon" variant="ghost" aria-label={t.common.share} onClick={() => void shareOrCopy({ url: l.url, title: profile.displayName, copiedMessage: t.common.copied })}>
                  <Share2 className="h-4 w-4" aria-hidden />
                </Button>
              )}
              <a href={l.url} target="_blank" rel="noopener noreferrer" aria-label={t.common.open} className="inline-flex h-11 w-11 items-center justify-center rounded-xl text-muted hover:bg-surface-2">
                <ExternalLink className="h-4 w-4" aria-hidden />
              </a>
            </div>
          </li>
        ))}
      </ul>
    </Card>
  );
}

