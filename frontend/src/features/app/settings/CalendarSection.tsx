import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { CalendarDays, FileUp, Link2, RefreshCw, Trash2 } from 'lucide-react';
import { useRef, useState } from 'react';
import { Badge, Button, Card, Input, Notice, SectionTitle, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { ArtistProfile, ImportResult } from '@/lib/api/types';
import { formatDateTime } from '@/lib/format';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';

export function CalendarSection({ profile }: { profile: ArtistProfile }) {
  const { t, locale } = useT();
  const qc = useQueryClient();
  const feeds = useQuery({ queryKey: keys.ical, queryFn: api.icalFeeds });
  const [url, setUrl] = useState('');
  const [name, setName] = useState('Google Calendar');
  const fileRef = useRef<HTMLInputElement>(null);

  const onImported = (res: ImportResult) => {
    void qc.invalidateQueries({ queryKey: keys.ical });
    void qc.invalidateQueries({ queryKey: keys.agendaAll });
    showToast({ title: t.settings.imported(res.imported), variant: 'success' });
    if (res.conflictingAppointmentIds.length > 0) {
      showToast({ title: t.settings.importConflicts(res.conflictingAppointmentIds.length), variant: 'error', duration: 10_000 });
    }
  };
  const addUrl = useMutation({
    mutationFn: () => api.addIcalUrl({ name: name.trim() || undefined, url: url.trim() }),
    onSuccess: (res) => {
      setUrl('');
      onImported(res);
    },
  });
  const upload = useMutation({ mutationFn: (file: File) => api.importIcalFile(file, file.name.replace(/\.ics$/i, '')), onSuccess: onImported });
  const refresh = useMutation({
    mutationFn: (id: string) => api.refreshIcal(id),
    onSuccess: onImported,
    onError: (e) => {
      void qc.invalidateQueries({ queryKey: keys.ical });
      showToast({ title: errorMessage(e, t), variant: 'error' });
    },
  });
  const remove = useMutation({
    mutationFn: (id: string) => api.deleteIcal(id),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: keys.ical });
      void qc.invalidateQueries({ queryKey: keys.agendaAll });
      showToast({ title: t.common.deleted, variant: 'success' });
    },
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
  });

  return (
    <div className="flex flex-col gap-5">
      <Card as="section">
        <SectionTitle>
          <span className="inline-flex items-center gap-2">
            <CalendarDays className="h-5 w-5 text-accent" aria-hidden />
            {t.settings.gcalTitle}
          </span>
        </SectionTitle>
        <p className="mb-4 text-sm text-muted">{t.settings.gcalSteps}</p>
        <form
          className="grid gap-3 sm:grid-cols-[1fr_2fr]"
          onSubmit={(e) => {
            e.preventDefault();
            addUrl.mutate();
          }}
        >
          <Input label={t.settings.feedName} value={name} onChange={(e) => setName(e.target.value)} maxLength={80} error={fieldError(addUrl.error, 'name')} />
          <Input
            label={t.settings.feedUrl}
            type="url"
            inputMode="url"
            placeholder="https://calendar.google.com/calendar/ical/…/basic.ics"
            value={url}
            onChange={(e) => setUrl(e.target.value)}
            error={fieldError(addUrl.error, 'url')}
            autoComplete="off"
            spellCheck={false}
            required
          />
          {addUrl.error && !fieldError(addUrl.error, 'url') && (
            <Notice tone="danger" className="sm:col-span-2">
              {errorMessage(addUrl.error, t)}
            </Notice>
          )}
          <div className="flex justify-end sm:col-span-2">
            <Button type="submit" loading={addUrl.isPending} disabled={!url.trim()}>
              <Link2 className="h-4 w-4" aria-hidden />
              {t.settings.addFeed}
            </Button>
          </div>
        </form>
        <div className="mt-4 flex flex-wrap items-center justify-between gap-2 border-t border-line pt-4">
          <p className="text-sm text-muted">{t.settings.orUpload}</p>
          <input
            ref={fileRef}
            type="file"
            accept=".ics,text/calendar"
            className="sr-only"
            tabIndex={-1}
            onChange={(e) => {
              const file = e.target.files?.[0];
              if (file) upload.mutate(file);
              e.target.value = '';
            }}
          />
          <Button variant="outline" loading={upload.isPending} onClick={() => fileRef.current?.click()}>
            <FileUp className="h-4 w-4" aria-hidden />
            {t.settings.upload}
          </Button>
        </div>
        {upload.error && (
          <Notice tone="danger" className="mt-3">
            {errorMessage(upload.error, t)}
          </Notice>
        )}
      </Card>

      <Card as="section">
        <SectionTitle>{t.settings.feeds}</SectionTitle>
        {feeds.isPending ? (
          <Spinner />
        ) : feeds.isError ? (
          <Notice tone="danger">{errorMessage(feeds.error, t)}</Notice>
        ) : feeds.data.length === 0 ? (
          <p className="text-sm text-muted">{t.settings.noFeeds}</p>
        ) : (
          <ul className="flex flex-col divide-y divide-line">
            {feeds.data.map((f) => (
              <li key={f.id} className="flex flex-wrap items-center justify-between gap-2 py-3">
                <div className="min-w-0">
                  <p className="flex flex-wrap items-center gap-2 font-semibold">
                    {f.name}
                    <Badge>{f.hasUrl ? 'iCal URL' : t.settings.fileFeed}</Badge>
                  </p>
                  {f.urlHint && <p className="truncate font-mono text-xs text-muted">{f.urlHint}</p>}
                  <p className="text-xs text-muted">
                    {f.lastImportedAt ? t.settings.lastImport(formatDateTime(f.lastImportedAt, profile.timeZone, locale), f.lastEventCount) : t.settings.neverImported}
                  </p>
                  {f.lastError && <p className="text-xs font-medium text-danger">{f.lastError}</p>}
                </div>
                <div className="flex shrink-0 items-center gap-1">
                  {f.hasUrl && (
                    <Button size="sm" variant="outline" loading={refresh.isPending && refresh.variables === f.id} onClick={() => refresh.mutate(f.id)}>
                      <RefreshCw className="h-4 w-4" aria-hidden />
                      {t.settings.refresh}
                    </Button>
                  )}
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label={t.common.delete}
                    loading={remove.isPending && remove.variables === f.id}
                    onClick={() => remove.mutate(f.id)}
                  >
                    {!(remove.isPending && remove.variables === f.id) && <Trash2 className="h-4 w-4" aria-hidden />}
                  </Button>
                </div>
              </li>
            ))}
          </ul>
        )}
      </Card>
    </div>
  );
}
