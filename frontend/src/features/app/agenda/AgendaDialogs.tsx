import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { Modal } from '@/components/ui/Modal';
import { Button, Checkbox, Input, Notice, Segmented, Select, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { Appointment, BlockResult, Location, Service } from '@/lib/api/types';
import { addDays, localDate, localTime, zonedToUtc } from '@/lib/datetime';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';

function useInvalidateAgenda() {
  const qc = useQueryClient();
  return () => {
    void qc.invalidateQueries({ queryKey: keys.agendaAll });
    void qc.invalidateQueries({ queryKey: keys.slots });
  };
}

export function BlockDialog({
  open,
  onOpenChange,
  date,
  timeZone,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  date: string;
  timeZone: string;
}) {
  const { t } = useT();
  const invalidate = useInvalidateAgenda();
  const [kind, setKind] = useState<'range' | 'timed'>('range');
  const [form, setForm] = useState({ startDate: date, endDate: addDays(date, 6), day: date, start: '12:00', end: '14:00', title: '' });
  const create = useMutation({
    mutationFn: () =>
      kind === 'range'
        ? api.createBlock({ allDay: true, startDate: form.startDate, endDate: form.endDate, title: form.title.trim() || undefined })
        : api.createBlock({
            allDay: false,
            startsAt: zonedToUtc(form.day, form.start, timeZone).toISOString(),
            endsAt: zonedToUtc(form.day, form.end, timeZone).toISOString(),
            title: form.title.trim() || undefined,
          }),
    onSuccess: (res: BlockResult) => {
      invalidate();
      onOpenChange(false);
      if (res.conflictingAppointmentIds.length) {
        showToast({ title: t.agenda.blockCreated, description: t.agenda.blockConflicts(res.conflictingAppointmentIds.length), variant: 'error', duration: 10000 });
      } else {
        showToast({ title: t.agenda.blockCreated, variant: 'success' });
      }
    },
  });
  const err = (f: string) => fieldError(create.error, f);
  return (
    <Modal
      open={open}
      onOpenChange={onOpenChange}
      title={t.agenda.blockTitle}
      footer={
        <>
          <Button variant="ghost" onClick={() => onOpenChange(false)}>
            {t.common.cancel}
          </Button>
          <Button loading={create.isPending} onClick={() => create.mutate()}>
            {t.agenda.blockDates}
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-4">
        <Segmented
          label={t.agenda.blockKind}
          value={kind}
          onChange={setKind}
          options={[
            { value: 'range', label: t.agenda.blockRange },
            { value: 'timed', label: t.agenda.blockTimed },
          ]}
        />
        {kind === 'range' ? (
          <div className="grid grid-cols-2 gap-3">
            <Input
              type="date"
              label={t.agenda.firstDay}
              value={form.startDate}
              onChange={(e) => setForm({ ...form, startDate: e.target.value, endDate: e.target.value > form.endDate ? e.target.value : form.endDate })}
              error={err('startDate')}
            />
            <Input type="date" label={t.agenda.lastDay} min={form.startDate} value={form.endDate} onChange={(e) => setForm({ ...form, endDate: e.target.value })} error={err('endDate')} />
          </div>
        ) : (
          <div className="grid grid-cols-2 gap-3">
            <Input type="date" label={t.agenda.date} value={form.day} onChange={(e) => setForm({ ...form, day: e.target.value })} wrapperClassName="col-span-2" />
            <Input type="time" label={t.agenda.start} value={form.start} onChange={(e) => setForm({ ...form, start: e.target.value })} />
            <Input type="time" label={t.agenda.end} value={form.end} onChange={(e) => setForm({ ...form, end: e.target.value })} error={err('endsAt')} />
          </div>
        )}
        <Input label={t.agenda.label} hint={t.agenda.labelHint} value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} error={err('title')} maxLength={200} />
        {create.error && <Notice tone="danger">{errorMessage(create.error, t)}</Notice>}
      </div>
    </Modal>
  );
}

export function NewAppointmentDialog({
  open,
  onOpenChange,
  date,
  locations,
  services,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  date: string;
  locations: Location[];
  services: Service[];
}) {
  const { t } = useT();
  const invalidate = useInvalidateAgenda();
  const active = locations.filter((l) => l.isActive);
  const [form, setForm] = useState({
    locationId: active[0]?.id ?? '',
    serviceId: '',
    date,
    time: '12:00',
    duration: '60',
    clientName: '',
    clientEmail: '',
    notes: '',
    notify: true,
  });
  const location = active.find((l) => l.id === form.locationId);
  const create = useMutation({
    mutationFn: () =>
      api.createAppointment({
        locationId: form.locationId,
        serviceId: form.serviceId || undefined,
        startsAt: zonedToUtc(form.date, form.time, location?.timeZone ?? 'UTC').toISOString(),
        durationMinutes: Number(form.duration),
        clientName: form.clientName.trim() || undefined,
        clientEmail: form.clientEmail.trim() || undefined,
        notes: form.notes.trim() || undefined,
        notifyClient: form.notify && !!form.clientEmail.trim(),
      }),
    onSuccess: () => {
      invalidate();
      onOpenChange(false);
      showToast({ title: t.agenda.created, variant: 'success' });
    },
  });
  const err = (f: string) => fieldError(create.error, f);
  return (
    <Modal
      open={open}
      onOpenChange={onOpenChange}
      title={t.agenda.newAppointment}
      footer={
        <>
          <Button variant="ghost" onClick={() => onOpenChange(false)}>
            {t.common.cancel}
          </Button>
          <Button loading={create.isPending} disabled={!form.locationId} onClick={() => create.mutate()}>
            {t.common.save}
          </Button>
        </>
      }
    >
      <div className="grid grid-cols-2 gap-3">
        <Select label={t.agenda.location} value={form.locationId} onChange={(e) => setForm({ ...form, locationId: e.target.value })} wrapperClassName="col-span-2" error={err('locationId')}>
          {active.map((l) => (
            <option key={l.id} value={l.id}>
              {l.name}
              {l.city ? ` · ${l.city}` : ''}
            </option>
          ))}
        </Select>
        <Select
          label={t.agenda.service}
          value={form.serviceId}
          onChange={(e) => {
            const svc = services.find((s) => s.id === e.target.value);
            setForm({ ...form, serviceId: e.target.value, duration: svc ? String(svc.durationMinutes) : form.duration });
          }}
          wrapperClassName="col-span-2"
        >
          <option value="">{t.agenda.noService}</option>
          {services.map((s) => (
            <option key={s.id} value={s.id}>
              {s.title}
            </option>
          ))}
        </Select>
        <Input type="date" label={t.agenda.date} value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value })} error={err('startsAt')} />
        <Input type="time" label={t.agenda.start} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} />
        <Input
          type="number"
          label={t.agenda.duration}
          min={15}
          max={840}
          step={15}
          value={form.duration}
          onChange={(e) => setForm({ ...form, duration: e.target.value })}
          error={err('durationMinutes')}
          wrapperClassName="col-span-2"
        />
        <Input label={t.agenda.clientName} value={form.clientName} onChange={(e) => setForm({ ...form, clientName: e.target.value })} error={err('clientName')} />
        <Input type="email" label={t.agenda.clientEmail} value={form.clientEmail} onChange={(e) => setForm({ ...form, clientEmail: e.target.value })} error={err('clientEmail')} />
        <Textarea label={t.agenda.notes} value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} wrapperClassName="col-span-2" rows={2} />
        {form.clientEmail.trim() && (
          <Checkbox className="col-span-2" label={t.agenda.notifyClient} checked={form.notify} onChange={(e) => setForm({ ...form, notify: e.target.checked })} />
        )}
        {location && <p className="col-span-2 text-xs text-muted">{t.common.timesIn(location.timeZone)}</p>}
        {create.error && (
          <Notice tone="danger" className="col-span-2">
            {errorMessage(create.error, t)}
          </Notice>
        )}
      </div>
    </Modal>
  );
}

export function RescheduleDialog({
  appointment,
  onClose,
  locations,
}: {
  appointment: Appointment;
  onClose: () => void;
  locations: Location[];
}) {
  const { t } = useT();
  const invalidate = useInvalidateAgenda();
  const duration = Math.round((Date.parse(appointment.endsAt) - Date.parse(appointment.startsAt)) / 60_000);
  const [form, setForm] = useState({
    locationId: appointment.locationId,
    date: localDate(appointment.startsAt, appointment.timeZone),
    time: localTime(appointment.startsAt, appointment.timeZone),
    duration: String(duration),
    notify: !!appointment.clientEmail,
  });
  const tz = locations.find((l) => l.id === form.locationId)?.timeZone ?? appointment.timeZone;
  const save = useMutation({
    mutationFn: () =>
      api.rescheduleAppointment(appointment.id, {
        startsAt: zonedToUtc(form.date, form.time, tz).toISOString(),
        durationMinutes: Number(form.duration),
        locationId: form.locationId !== appointment.locationId ? form.locationId : undefined,
        notifyClient: form.notify,
      }),
    onSuccess: () => {
      invalidate();
      onClose();
      showToast({ title: t.agenda.rescheduled, variant: 'success' });
    },
  });
  return (
    <Modal
      open
      onOpenChange={(o) => !o && onClose()}
      title={t.agenda.reschedule}
      description={appointment.clientName}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t.common.cancel}
          </Button>
          <Button loading={save.isPending} onClick={() => save.mutate()}>
            {t.common.save}
          </Button>
        </>
      }
    >
      <div className="grid grid-cols-2 gap-3">
        <Select label={t.agenda.location} value={form.locationId} onChange={(e) => setForm({ ...form, locationId: e.target.value })} wrapperClassName="col-span-2">
          {locations
            .filter((l) => l.isActive || l.id === appointment.locationId)
            .map((l) => (
              <option key={l.id} value={l.id}>
                {l.name}
              </option>
            ))}
        </Select>
        <Input type="date" label={t.agenda.date} value={form.date} onChange={(e) => setForm({ ...form, date: e.target.value })} />
        <Input type="time" label={t.agenda.start} value={form.time} onChange={(e) => setForm({ ...form, time: e.target.value })} />
        <Input
          type="number"
          label={t.agenda.duration}
          min={15}
          max={840}
          step={15}
          value={form.duration}
          onChange={(e) => setForm({ ...form, duration: e.target.value })}
          wrapperClassName="col-span-2"
          error={fieldError(save.error, 'durationMinutes')}
        />
        {appointment.clientEmail && (
          <Checkbox className="col-span-2" label={t.agenda.notifyClient} checked={form.notify} onChange={(e) => setForm({ ...form, notify: e.target.checked })} />
        )}
        <p className="col-span-2 text-xs text-muted">{t.common.timesIn(tz)}</p>
        {save.error && (
          <Notice tone="danger" className="col-span-2">
            {errorMessage(save.error, t)}
          </Notice>
        )}
      </div>
    </Modal>
  );
}

export function CancelDialog({
  appointment,
  onClose,
  onCancelled,
}: {
  appointment: Appointment;
  onClose: () => void;
  onCancelled: (appointment: Appointment) => void;
}) {
  const { t } = useT();
  const invalidate = useInvalidateAgenda();
  const [reason, setReason] = useState('');
  const [notify, setNotify] = useState(!!appointment.clientEmail);
  const cancel = useMutation({
    mutationFn: () => api.cancelAppointment(appointment.id, { reason: reason.trim() || undefined, notifyClient: notify }),
    onSuccess: () => {
      invalidate();
      onClose();
      onCancelled(appointment);
    },
  });
  return (
    <Modal
      open
      onOpenChange={(o) => !o && onClose()}
      title={t.agenda.cancelTitle}
      description={appointment.clientName}
      footer={
        <>
          <Button variant="ghost" onClick={onClose}>
            {t.common.back}
          </Button>
          <Button variant="danger" loading={cancel.isPending} onClick={() => cancel.mutate()}>
            {t.agenda.cancel}
          </Button>
        </>
      }
    >
      <div className="flex flex-col gap-3">
        <Textarea label={t.agenda.reason} value={reason} onChange={(e) => setReason(e.target.value)} maxLength={500} rows={2} />
        {appointment.clientEmail && <Checkbox label={t.agenda.notifyClient} checked={notify} onChange={(e) => setNotify(e.target.checked)} />}
        {cancel.error && <Notice tone="danger">{errorMessage(cancel.error, t)}</Notice>}
      </div>
    </Modal>
  );
}
