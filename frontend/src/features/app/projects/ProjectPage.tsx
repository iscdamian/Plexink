import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowLeft, Ban, CalendarCheck2, CheckCircle2, Pencil, Plus, Trash2, XCircle } from 'lucide-react';
import { useState } from 'react';
import { Link, useParams } from 'react-router';
import { QuoteBadge, StageBadge } from '@/components/StatusBadge';
import { Menu } from '@/components/ui/Menu';
import { Modal } from '@/components/ui/Modal';
import { Badge, Button, Card, Checkbox, Input, Notice, SectionTitle, Segmented, Select, Spinner, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import { ApiError, isApiError } from '@/lib/api/client';
import type { DepositKind, Location, PaymentMethod, Project, ScheduleItemResult, ScheduleMode, Service, Session } from '@/lib/api/types';
import { localDate, localTime, todayIn, zonedToUtc } from '@/lib/datetime';
import { formatDateOnly, formatDateTime, formatDuration, formatMoney, formatTime, minorToInput, parseMoney } from '@/lib/format';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { cn } from '@/lib/cn';
import { keys, useLocations, useProfile, useServices } from '../hooks';

export default function ProjectPage() {
  const { id = '' } = useParams();
  const { t } = useT();
  const project = useQuery({ queryKey: keys.project(id), queryFn: () => api.project(id) });
  const locations = useLocations();
  const services = useServices();
  const profile = useProfile();
  return (
    <div>
      {project.data && (
        <Link to={`/app/requests/${project.data.requestId}`} className="mb-3 inline-flex min-h-11 items-center gap-1.5 text-sm text-muted hover:text-fg">
          <ArrowLeft className="h-4 w-4" aria-hidden />
          {t.project.request}
        </Link>
      )}
      {project.isPending || locations.isPending || services.isPending ? (
        <Spinner />
      ) : project.isError ? (
        <Notice tone="danger">{errorMessage(project.error, t)}</Notice>
      ) : (
        <ProjectView
          project={project.data}
          locations={locations.data ?? []}
          services={services.data ?? []}
          timeZone={profile.data?.timeZone ?? Intl.DateTimeFormat().resolvedOptions().timeZone}
        />
      )}
    </div>
  );
}

/** Mutations return the updated ProjectDto: write it to the cache; on stale/invalid state, reload. */
function useProjectMutation<V>(project: Project, fn: (vars: V) => Promise<Project>, success?: string) {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: fn,
    onSuccess: (p) => {
      qc.setQueryData(keys.project(project.id), p);
      void qc.invalidateQueries({ queryKey: keys.requestsAll });
      if (success) showToast({ title: success, variant: 'success' });
    },
    onError: (error) => {
      if (isApiError(error, 'stale_version') || isApiError(error, 'invalid_transition')) void qc.invalidateQueries({ queryKey: keys.project(project.id) });
    },
  });
}

function ProjectView({ project, locations, services, timeZone }: { project: Project; locations: Location[]; services: Service[]; timeZone: string }) {
  const { t, locale } = useT();
  const [confirmCancel, setConfirmCancel] = useState(false);
  const [notify, setNotify] = useState(true);
  const cancel = useProjectMutation(project, () => api.cancelProject(project.id, notify), t.project.cancelled);
  const money = (minor: number) => formatMoney(minor, project.currency, locale);
  const accepted = project.quotes.find((q) => q.status === 'Accepted');
  const closed = project.status === 'Cancelled' || project.status === 'Completed';
  const totalMinutes = project.sessions.filter((s) => s.status !== 'Cancelled').reduce((sum, s) => sum + s.durationMinutes, 0);

  return (
    <div className="flex flex-col gap-5">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <div className="flex flex-wrap items-center gap-2">
            <h1 className="text-2xl font-bold tracking-tight sm:text-3xl">{project.clientName}</h1>
            <StageBadge stage={project.status} />
          </div>
          <p className="mt-1 line-clamp-2 text-sm text-muted">{project.idea}</p>
        </div>
        {!closed && (
          <Menu
            label={t.project.title}
            items={[{ label: t.project.cancelProject, icon: <Ban className="h-4 w-4" />, onSelect: () => setConfirmCancel(true), danger: true }]}
          />
        )}
      </div>

      <Card as="section">
        <dl className="grid grid-cols-2 gap-4 text-sm sm:grid-cols-4">
          <div>
            <dt className="text-xs text-muted">{t.project.accepted}</dt>
            <dd className="text-lg font-bold">{accepted ? money(accepted.totalMinor) : '—'}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{t.project.depositRequired}</dt>
            <dd className="text-lg font-bold">{money(project.depositRequiredMinor)}</dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{t.project.depositReconciled}</dt>
            <dd className={cn('flex items-center gap-1 text-lg font-bold', project.depositSatisfied ? 'text-success' : 'text-warning')}>
              {project.depositSatisfied ? <CheckCircle2 className="h-4 w-4" aria-hidden /> : <XCircle className="h-4 w-4" aria-hidden />}
              {money(project.depositReconciledMinor)}
            </dd>
          </div>
          <div>
            <dt className="text-xs text-muted">{t.project.totalTime}</dt>
            <dd className="text-lg font-bold">{totalMinutes ? formatDuration(totalMinutes) : '—'}</dd>
          </div>
        </dl>
      </Card>

      <div className="grid gap-5 lg:grid-cols-2">
        <div className="flex flex-col gap-5">
          {!closed && !accepted && <QuoteEditor project={project} />}
          <QuoteHistory project={project} />
          <Deposits project={project} closed={closed} />
        </div>
        <div className="flex flex-col gap-5">
          <Sessions project={project} locations={locations} closed={closed} />
          {!closed && <Scheduler project={project} locations={locations} services={services} timeZone={timeZone} />}
        </div>
      </div>

      <Modal
        open={confirmCancel}
        onOpenChange={setConfirmCancel}
        title={t.project.cancelProject}
        description={t.project.cancelConfirm}
        footer={
          <>
            <Button variant="ghost" onClick={() => setConfirmCancel(false)}>
              {t.common.back}
            </Button>
            <Button variant="danger" loading={cancel.isPending} onClick={() => cancel.mutate(undefined, { onSuccess: () => setConfirmCancel(false) })}>
              {t.project.cancelProject}
            </Button>
          </>
        }
      >
        <Checkbox label={t.agenda.notifyClient} checked={notify} onChange={(e) => setNotify(e.target.checked)} />
        {cancel.error && (
          <Notice tone="danger" className="mt-3">
            {errorMessage(cancel.error, t)}
          </Notice>
        )}
      </Modal>
    </div>
  );
}

function QuoteEditor({ project }: { project: Project }) {
  const { t, locale } = useT();
  const draft = project.quotes.find((q) => q.status === 'Draft');
  const base = draft ?? project.quotes[project.quotes.length - 1];
  const [form, setForm] = useState({
    total: base && base.totalMinor > 0 ? minorToInput(base.totalMinor, project.currency) : '',
    depositKind: (base?.depositKind ?? 'Percent') as DepositKind,
    depositValue:
      base?.depositKind === 'Fixed' ? minorToInput(base.depositValue, project.currency) : base?.depositKind === 'Percent' ? String(base.depositValue) : '30',
    estimatedSessions: base?.estimatedSessions != null ? String(base.estimatedSessions) : '1',
    notes: base?.notes ?? '',
    terms: base?.terms ?? '',
    validDays: '14',
  });
  const totalMinor = parseMoney(form.total, project.currency);
  const depositValue =
    form.depositKind === 'Fixed' ? parseMoney(form.depositValue, project.currency) : form.depositKind === 'Percent' ? Number(form.depositValue) || 0 : 0;
  const computedDeposit =
    totalMinor == null ? null : form.depositKind === 'Fixed' ? (depositValue ?? 0) : form.depositKind === 'Percent' ? Math.round((totalMinor * (depositValue ?? 0)) / 100) : 0;

  const body = () => ({
    totalMinor: totalMinor ?? 0,
    depositKind: form.depositKind,
    depositValue: depositValue ?? 0,
    estimatedSessions: form.estimatedSessions ? Number(form.estimatedSessions) : undefined,
    notes: form.notes.trim() || undefined,
    terms: form.terms.trim() || undefined,
    validDays: form.validDays ? Number(form.validDays) : undefined,
  });
  const save = useProjectMutation(project, () => api.saveQuote(project.id, body()), t.project.draftSaved);
  const send = useProjectMutation(
    project,
    async () => {
      await api.saveQuote(project.id, body());
      return api.sendQuote(project.id);
    },
    t.project.quoteSent,
  );
  const error = save.error ?? send.error;
  const err = (f: string) => fieldError(error, f);

  return (
    <Card as="section">
      <SectionTitle actions={draft && <QuoteBadge status="Draft" />}>{t.project.quote}</SectionTitle>
      <div className="grid grid-cols-2 gap-3">
        <Input
          label={`${t.project.total} (${project.currency})`}
          inputMode="decimal"
          value={form.total}
          onChange={(e) => setForm({ ...form, total: e.target.value })}
          error={err('totalMinor') ?? (form.total && totalMinor == null ? t.errors.fixFields : undefined)}
          wrapperClassName="col-span-2"
        />
        <Select label={t.project.depositKind} value={form.depositKind} onChange={(e) => setForm({ ...form, depositKind: e.target.value as DepositKind })}>
          {(['None', 'Percent', 'Fixed'] as DepositKind[]).map((k) => (
            <option key={k} value={k}>
              {t.enums.depositKind[k]}
            </option>
          ))}
        </Select>
        {form.depositKind !== 'None' ? (
          <Input
            label={form.depositKind === 'Percent' ? t.project.depositValuePercent : `${t.project.depositValueFixed} (${project.currency})`}
            inputMode="decimal"
            value={form.depositValue}
            onChange={(e) => setForm({ ...form, depositValue: e.target.value })}
            error={err('depositValue')}
          />
        ) : (
          <div />
        )}
        <Input
          type="number"
          label={t.project.estimatedSessions}
          min={1}
          max={50}
          value={form.estimatedSessions}
          onChange={(e) => setForm({ ...form, estimatedSessions: e.target.value })}
          error={err('estimatedSessions')}
        />
        <Input type="number" label={t.project.validDays} min={1} max={90} value={form.validDays} onChange={(e) => setForm({ ...form, validDays: e.target.value })} error={err('validDays')} />
        <Textarea label={t.project.notes} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} wrapperClassName="col-span-2" rows={3} />
        <Textarea label={t.project.terms} value={form.terms} onChange={(e) => setForm({ ...form, terms: e.target.value })} wrapperClassName="col-span-2" rows={2} />
      </div>
      {computedDeposit != null && form.depositKind !== 'None' && (
        <p className="mt-3 text-sm font-medium">{t.project.computedDeposit(formatMoney(computedDeposit, project.currency, locale))}</p>
      )}
      {error && !err('totalMinor') && (
        <Notice tone="danger" className="mt-3">
          {errorMessage(error, t)}
        </Notice>
      )}
      <div className="mt-4 flex flex-wrap justify-end gap-2">
        <Button variant="outline" loading={save.isPending} disabled={send.isPending || totalMinor == null} onClick={() => save.mutate(undefined)}>
          {t.project.saveDraft}
        </Button>
        <Button loading={send.isPending} disabled={save.isPending || !totalMinor} onClick={() => send.mutate(undefined)}>
          {t.project.sendQuote}
        </Button>
      </div>
    </Card>
  );
}

function QuoteHistory({ project }: { project: Project }) {
  const { t, locale } = useT();
  const list = project.quotes.filter((q) => q.status !== 'Draft');
  if (list.length === 0) return null;
  return (
    <Card as="section">
      <SectionTitle>{t.project.history}</SectionTitle>
      <ul className="flex flex-col divide-y divide-line">
        {[...list].reverse().map((q) => (
          <li key={q.id} className="flex items-center justify-between gap-3 py-2.5">
            <div>
              <p className="text-sm font-semibold">
                {t.portal.quoteN(q.number)} · {formatMoney(q.totalMinor, q.currency, locale)}
              </p>
              <p className="text-xs text-muted">
                {t.portal.deposit}: {formatMoney(q.depositMinor, q.currency, locale)}
                {q.sentAt && ` · ${t.project.sent(formatDateOnly(q.sentAt.slice(0, 10), locale))}`}
                {q.status === 'Sent' && q.expiresAt && ` · ${t.project.expires(formatDateOnly(q.expiresAt.slice(0, 10), locale))}`}
              </p>
            </div>
            <QuoteBadge status={q.status} />
          </li>
        ))}
      </ul>
    </Card>
  );
}

function Deposits({ project, closed }: { project: Project; closed: boolean }) {
  const { t, locale } = useT();
  const accepted = project.quotes.find((q) => q.status === 'Accepted');
  const [form, setForm] = useState({ amount: '', method: 'Offline' as PaymentMethod, reference: '', reconciled: true });
  const amountMinor = parseMoney(form.amount, project.currency);
  const record = useProjectMutation(
    project,
    () => api.recordDeposit(project.id, { amountMinor: amountMinor ?? 0, method: form.method, reference: form.reference.trim() || undefined, reconciled: form.reconciled }),
    t.project.depositRecorded,
  );
  const reconcile = useProjectMutation(project, (depositId: string) => api.reconcileDeposit(project.id, depositId), t.common.saved);
  const voidDep = useProjectMutation(project, (depositId: string) => api.voidDeposit(project.id, depositId), t.common.saved);
  const remaining = Math.max(0, project.depositRequiredMinor - project.depositReconciledMinor);

  return (
    <Card as="section">
      <SectionTitle>{t.project.deposits}</SectionTitle>
      {project.deposits.length === 0 ? (
        <p className="text-sm text-muted">{t.project.noDeposits}</p>
      ) : (
        <ul className="mb-3 flex flex-col divide-y divide-line">
          {project.deposits.map((d) => (
            <li key={d.id} className="flex flex-wrap items-center justify-between gap-2 py-2.5">
              <div className={cn(d.status === 'Voided' && 'opacity-60')}>
                <p className={cn('text-sm font-semibold', d.status === 'Voided' && 'line-through')}>
                  {formatMoney(d.amountMinor, d.currency, locale)} · {t.enums.method[d.method]}
                </p>
                <p className="text-xs text-muted">
                  {formatDateOnly(d.createdAt.slice(0, 10), locale)}
                  {d.reference && ` · ${d.reference}`}
                </p>
              </div>
              <div className="flex items-center gap-2">
                <Badge tone={d.status === 'Reconciled' ? 'success' : d.status === 'Voided' ? 'neutral' : 'warning'}>{t.status.deposit[d.status]}</Badge>
                {d.status === 'Recorded' && !closed && (
                  <Button size="sm" variant="outline" loading={reconcile.isPending && reconcile.variables === d.id} onClick={() => reconcile.mutate(d.id)}>
                    {t.project.reconcile}
                  </Button>
                )}
                {d.status !== 'Voided' && !closed && (
                  <Button size="sm" variant="ghost" loading={voidDep.isPending && voidDep.variables === d.id} onClick={() => voidDep.mutate(d.id)}>
                    {t.project.void}
                  </Button>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
      {(reconcile.error || voidDep.error) && <Notice tone="danger">{errorMessage(reconcile.error ?? voidDep.error, t)}</Notice>}
      {!closed &&
        (accepted ? (
          <form
            className="mt-2 grid grid-cols-2 gap-3 border-t border-line pt-4"
            onSubmit={(e) => {
              e.preventDefault();
              record.mutate(undefined, { onSuccess: () => setForm({ amount: '', method: 'Offline', reference: '', reconciled: true }) });
            }}
          >
            <p className="col-span-2 text-sm font-semibold">{t.project.recordDeposit}</p>
            <Input
              label={`${t.project.amount} (${project.currency})`}
              inputMode="decimal"
              placeholder={remaining ? minorToInput(remaining, project.currency) : undefined}
              value={form.amount}
              onChange={(e) => setForm({ ...form, amount: e.target.value })}
              error={fieldError(record.error, 'amountMinor')}
            />
            <Select label={t.project.method} value={form.method} onChange={(e) => setForm({ ...form, method: e.target.value as PaymentMethod })}>
              {(['Offline', 'ExternalLink'] as PaymentMethod[]).map((m) => (
                <option key={m} value={m}>
                  {t.enums.method[m]}
                </option>
              ))}
            </Select>
            <Input label={t.project.reference} value={form.reference} onChange={(e) => setForm({ ...form, reference: e.target.value })} wrapperClassName="col-span-2" />
            <Checkbox className="col-span-2" label={t.project.reconciledNow} checked={form.reconciled} onChange={(e) => setForm({ ...form, reconciled: e.target.checked })} />
            {record.error && !fieldError(record.error, 'amountMinor') && (
              <Notice tone="danger" className="col-span-2">
                {errorMessage(record.error, t)}
              </Notice>
            )}
            <div className="col-span-2 flex justify-end">
              <Button type="submit" loading={record.isPending} disabled={!amountMinor}>
                {t.project.recordDeposit}
              </Button>
            </div>
          </form>
        ) : (
          <p className="mt-2 text-xs text-muted">{t.project.needsAcceptedQuote}</p>
        ))}
    </Card>
  );
}

function SessionForm({
  project,
  locations,
  session,
  onDone,
}: {
  project: Project;
  locations: Location[];
  session?: Session;
  onDone: () => void;
}) {
  const { t } = useT();
  const [form, setForm] = useState({
    duration: String(session?.durationMinutes ?? 180),
    locationId: session?.locationId ?? '',
    notes: session?.notes ?? '',
  });
  const body = () => ({ durationMinutes: Number(form.duration), locationId: form.locationId || undefined, notes: form.notes.trim() || undefined });
  const save = useProjectMutation(project, () => (session ? api.updateSession(project.id, session.id, body()) : api.addSession(project.id, body())), t.common.saved);
  return (
    <form
      className="grid grid-cols-2 gap-3"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(undefined, { onSuccess: onDone });
      }}
    >
      <Input
        type="number"
        label={t.project.durationMinutes}
        min={15}
        max={840}
        step={15}
        value={form.duration}
        onChange={(e) => setForm({ ...form, duration: e.target.value })}
        error={fieldError(save.error, 'durationMinutes')}
      />
      <Select label={t.project.location} value={form.locationId} onChange={(e) => setForm({ ...form, locationId: e.target.value })}>
        <option value="">{t.project.defaultLocation}</option>
        {locations
          .filter((l) => l.isActive || l.id === session?.locationId)
          .map((l) => (
            <option key={l.id} value={l.id}>
              {l.name}
            </option>
          ))}
      </Select>
      <Textarea label={t.agenda.notes} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} rows={2} wrapperClassName="col-span-2" />
      {save.error && (
        <Notice tone="danger" className="col-span-2">
          {errorMessage(save.error, t)}
        </Notice>
      )}
      <div className="col-span-2 flex justify-end gap-2">
        <Button variant="ghost" onClick={onDone}>
          {t.common.cancel}
        </Button>
        <Button type="submit" loading={save.isPending}>
          {t.common.save}
        </Button>
      </div>
    </form>
  );
}

function Sessions({ project, locations, closed }: { project: Project; locations: Location[]; closed: boolean }) {
  const { t, locale } = useT();
  const [editing, setEditing] = useState<string | 'new' | null>(null);
  const remove = useProjectMutation(project, (sessionId: string) => api.deleteSession(project.id, sessionId), t.common.deleted);
  const locName = (id?: string) => locations.find((l) => l.id === id)?.name;
  return (
    <Card as="section">
      <SectionTitle
        actions={
          !closed &&
          editing !== 'new' && (
            <Button size="sm" variant="outline" onClick={() => setEditing('new')}>
              <Plus className="h-4 w-4" aria-hidden />
              {t.project.addSession}
            </Button>
          )
        }
      >
        {t.project.sessions}
      </SectionTitle>
      {project.sessions.length === 0 && editing !== 'new' && <p className="text-sm text-muted">{t.project.noSessions}</p>}
      <ul className="flex flex-col divide-y divide-line">
        {project.sessions.map((s) => (
          <li key={s.id} className="py-2.5">
            {editing === s.id ? (
              <SessionForm project={project} locations={locations} session={s} onDone={() => setEditing(null)} />
            ) : (
              <div className="flex items-center justify-between gap-2">
                <div className="min-w-0">
                  <p className="text-sm font-semibold">
                    {t.project.sessionN(s.number)} · {formatDuration(s.durationMinutes)}
                  </p>
                  <p className="truncate text-xs text-muted">
                    {s.startsAt && s.timeZone ? formatDateTime(s.startsAt, s.timeZone, locale) : locName(s.locationId) ?? t.project.defaultLocation}
                    {s.notes && ` · ${s.notes}`}
                  </p>
                </div>
                <div className="flex shrink-0 items-center gap-1">
                  <Badge tone={s.status === 'Scheduled' ? 'success' : s.status === 'Cancelled' ? 'danger' : 'neutral'}>{t.status.session[s.status]}</Badge>
                  {s.status === 'Scheduled' && s.startsAt && s.timeZone && (
                    <Link
                      to={`/app/agenda?date=${localDate(s.startsAt, s.timeZone)}`}
                      className="inline-flex h-11 w-11 items-center justify-center rounded-xl text-muted hover:bg-surface-2"
                      aria-label={t.project.viewInAgenda}
                    >
                      <CalendarCheck2 className="h-4 w-4" aria-hidden />
                    </Link>
                  )}
                  {s.status === 'Planned' && !closed && (
                    <>
                      <Button variant="ghost" size="icon" onClick={() => setEditing(s.id)} aria-label={t.common.edit}>
                        <Pencil className="h-4 w-4" aria-hidden />
                      </Button>
                      <Button variant="ghost" size="icon" loading={remove.isPending && remove.variables === s.id} onClick={() => remove.mutate(s.id)} aria-label={t.common.delete}>
                        {!(remove.isPending && remove.variables === s.id) && <Trash2 className="h-4 w-4" aria-hidden />}
                      </Button>
                    </>
                  )}
                </div>
              </div>
            )}
          </li>
        ))}
      </ul>
      {editing === 'new' && (
        <div className="mt-2 border-t border-line pt-4">
          <SessionForm project={project} locations={locations} onDone={() => setEditing(null)} />
        </div>
      )}
      {remove.error && <Notice tone="danger">{errorMessage(remove.error, t)}</Notice>}
    </Card>
  );
}


interface Pick {
  include: boolean;
  date: string;
  time: string;
  locationId: string;
}

function Scheduler({ project, locations, services, timeZone }: { project: Project; locations: Location[]; services: Service[]; timeZone: string }) {
  const { t } = useT();
  const qc = useQueryClient();
  const planned = project.sessions.filter((s) => s.status === 'Planned');
  const active = locations.filter((l) => l.isActive);
  const accepted = project.quotes.some((q) => q.status === 'Accepted');
  const [mode, setMode] = useState<ScheduleMode>('AllOrNothing');
  const [notify, setNotify] = useState(true);
  const [picks, setPicks] = useState<Record<string, Pick>>({});
  const [results, setResults] = useState<ScheduleItemResult[] | null>(null);
  const [failures, setFailures] = useState<Record<string, string>>({});
  const suggestible = services.filter((s) => s.active && s.bookingMode !== 'RequestOnly');
  const [suggestService, setSuggestService] = useState(suggestible[0]?.id ?? '');

  const pickFor = (s: Session): Pick =>
    picks[s.id] ?? { include: true, date: todayIn(timeZone), time: '', locationId: s.locationId ?? active[0]?.id ?? '' };
  const update = (s: Session, patch: Partial<Pick>) => {
    setPicks((p) => ({ ...p, [s.id]: { ...pickFor(s), ...patch } }));
    setFailures((f) => {
      const next = { ...f };
      delete next[s.id];
      return next;
    });
  };
  const tzOf = (locationId: string) => active.find((l) => l.id === locationId)?.timeZone ?? timeZone;
  const items = planned
    .map((s) => ({ s, p: pickFor(s) }))
    .filter(({ p }) => p.include && p.date && p.time && p.locationId)
    .map(({ s, p }) => ({ sessionId: s.id, startsAt: zonedToUtc(p.date, p.time, tzOf(p.locationId)).toISOString(), locationId: p.locationId }));

  const schedule = useMutation({
    mutationFn: () => api.schedule(project.id, { items, mode, notifyClient: notify }),
    onSuccess: (res) => {
      qc.setQueryData(keys.project(project.id), res.project);
      void qc.invalidateQueries({ queryKey: keys.agendaAll });
      void qc.invalidateQueries({ queryKey: keys.requestsAll });
      setResults(res.items);
      setFailures(Object.fromEntries(res.items.filter((i) => i.error).map((i) => [i.sessionId, i.error!])));
      const booked = res.items.filter((i) => i.appointmentId).length;
      if (booked) showToast({ title: t.project.scheduled(booked), variant: 'success' });
    },
    onError: (error) => {
      setResults(null);
      if (error instanceof ApiError && error.code === 'slot_unavailable' && error.problem.sessions) {
        setFailures(Object.fromEntries(error.problem.sessions.map((s) => [s.sessionId, s.error])));
      }
      if (isApiError(error, 'stale_version')) void qc.invalidateQueries({ queryKey: keys.project(project.id) });
    },
  });

  const gate = planned.length === 0 ? t.project.gatedNone : !accepted ? t.project.gatedQuote : !project.depositSatisfied ? t.project.gatedDeposit : null;

  return (
    <Card as="section">
      <SectionTitle>{t.project.scheduler}</SectionTitle>
      {gate ? (
        <Notice tone={planned.length === 0 ? 'info' : 'warning'}>{gate}</Notice>
      ) : (
        <div className="flex flex-col gap-4">
          <p className="text-sm text-muted">{t.project.schedulerHint}</p>
          {suggestible.length > 0 && (
            <Select label={t.project.suggestFrom} value={suggestService} onChange={(e) => setSuggestService(e.target.value)}>
              {suggestible.map((s) => (
                <option key={s.id} value={s.id}>
                  {s.title} ({formatDuration(s.durationMinutes)})
                </option>
              ))}
            </Select>
          )}
          <ul className="flex flex-col gap-3">
            {planned.map((s) => {
              const p = pickFor(s);
              const failure = failures[s.id];
              return (
                <li key={s.id} className={cn('rounded-xl border p-3', failure ? 'border-danger bg-danger/5' : 'border-line')}>
                  <div className="mb-2 flex items-center justify-between gap-2">
                    <p className="text-sm font-semibold">
                      {t.project.sessionN(s.number)} · {formatDuration(s.durationMinutes)}
                    </p>
                    <Checkbox label={t.project.include} checked={p.include} onChange={(e) => update(s, { include: e.target.checked })} />
                  </div>
                  <div className="grid grid-cols-2 gap-2 sm:grid-cols-3">
                    <Select label={t.project.location} value={p.locationId} onChange={(e) => update(s, { locationId: e.target.value })} wrapperClassName="col-span-2 sm:col-span-1">
                      {active.map((l) => (
                        <option key={l.id} value={l.id}>
                          {l.name}
                        </option>
                      ))}
                    </Select>
                    <Input type="date" label={t.project.pickDate} value={p.date} min={todayIn(timeZone)} onChange={(e) => update(s, { date: e.target.value })} />
                    <Input type="time" label={t.project.pickTime} value={p.time} onChange={(e) => update(s, { time: e.target.value })} />
                  </div>
                  {suggestService && p.date && p.include && (
                    <Suggestions serviceId={suggestService} date={p.date} locationId={p.locationId} selected={p.time} onPick={(time) => update(s, { time })} />
                  )}
                  {failure && <p className="mt-2 text-xs font-medium text-danger" role="alert">{failure}</p>}
                  {results?.find((r) => r.sessionId === s.id && r.appointmentId) && (
                    <p className="mt-2 text-xs font-medium text-success">{t.project.itemBooked}</p>
                  )}
                  <p className="mt-1 text-[11px] text-muted">{t.common.timesIn(tzOf(p.locationId))}</p>
                </li>
              );
            })}
          </ul>
          <div className="flex flex-col gap-2">
            <Segmented
              label={t.project.scheduler}
              value={mode}
              onChange={setMode}
              options={[
                { value: 'AllOrNothing', label: t.project.modeAll },
                { value: 'Progressive', label: t.project.modeProgressive },
              ]}
            />
            <p className="text-xs text-muted">{mode === 'AllOrNothing' ? t.project.modeAllHint : t.project.modeProgressiveHint}</p>
          </div>
          <Checkbox label={t.agenda.notifyClient} checked={notify} onChange={(e) => setNotify(e.target.checked)} />
          {schedule.error && <Notice tone="danger">{errorMessage(schedule.error, t)}</Notice>}
          <Button loading={schedule.isPending} disabled={items.length === 0} onClick={() => schedule.mutate()}>
            {t.project.schedule}
            {items.length > 0 && ` (${items.length})`}
          </Button>
          <p className="sr-only" aria-live="polite">
            {results ? results.map((r) => `${r.appointmentId ? t.project.itemBooked : t.project.itemFailed}`).join(', ') : ''}
          </p>
        </div>
      )}
    </Card>
  );
}

function Suggestions({
  serviceId,
  date,
  locationId,
  selected,
  onPick,
}: {
  serviceId: string;
  date: string;
  locationId: string;
  selected: string;
  onPick: (time: string) => void;
}) {
  const { locale } = useT();
  const slots = useQuery({
    queryKey: [...keys.slots, serviceId, date, locationId],
    queryFn: () => api.artistSlots({ service: serviceId, location: locationId || undefined, from: date, to: date }),
    staleTime: 30_000,
  });
  if (!slots.data?.length) return null;
  return (
    <div className="no-scrollbar mt-2 flex gap-1.5 overflow-x-auto pb-1">
      {slots.data.map((slot) => {
        const time = localTime(slot.startsAt, slot.timeZone);
        return (
          <button
            key={slot.startsAt}
            type="button"
            onClick={() => onPick(time)}
            aria-pressed={selected === time}
            className={cn(
              'min-h-9 shrink-0 rounded-lg border px-2.5 text-xs font-semibold',
              selected === time ? 'border-accent bg-accent text-accent-fg' : 'border-line hover:border-accent',
            )}
          >
            {formatTime(slot.startsAt, slot.timeZone, locale)}
          </button>
        );
      })}
    </div>
  );
}

