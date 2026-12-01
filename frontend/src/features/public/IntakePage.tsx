import { useMutation } from '@tanstack/react-query';
import { ImagePlus, PartyPopper, X } from 'lucide-react';
import { useEffect, useRef, useState, type FormEvent } from 'react';
import { useParams } from 'react-router';
import { BodyDiagram } from '@/components/BodyDiagram';
import { Button, ButtonLink, Card, Checkbox, Input, Notice, Select, Textarea } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { BodyMark, BodyView, ColorPreference, PublicArtist } from '@/lib/api/types';
import { parseMoney } from '@/lib/format';
import { downscaleImage } from '@/lib/image';
import { newKey, useIdempotencyKey } from '@/lib/idempotency';
import { errorMessage, fieldError } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { PublicArtistGate, ThemedFlowShell, usePublicArtist } from './shared';

const MAX_IMAGES = 5;

export default function IntakePage() {
  const { slug } = useParams();
  const query = usePublicArtist(slug);
  const { t } = useT();
  return (
    <PublicArtistGate query={query}>
      {(artist) => (
        <ThemedFlowShell artist={artist} title={t.intake.title}>
          {artist.acceptingRequests ? <IntakeForm artist={artist} /> : <Notice>{t.intake.closed}</Notice>}
        </ThemedFlowShell>
      )}
    </PublicArtistGate>
  );
}

interface PickedImage {
  id: string;
  blob: Blob;
  url: string;
}

function IntakeForm({ artist }: { artist: PublicArtist }) {
  const { t, apiLanguage } = useT();
  const key = useIdempotencyKey();
  const fileRef = useRef<HTMLInputElement>(null);
  const [images, setImages] = useState<PickedImage[]>([]);
  const [processing, setProcessing] = useState(false);
  const [mark, setMark] = useState<BodyMark | null>(null);
  const [view, setView] = useState<BodyView>('Front');
  const [form, setForm] = useState({
    name: '',
    email: '',
    phone: '',
    idea: '',
    placement: '',
    size: '',
    style: '',
    color: 'Unsure' as ColorPreference,
    isCoverUp: false,
    budget: '',
    dateFlexibility: '',
    preferredDates: '',
    consent: false,
  });
  const set = <K extends keyof typeof form>(k: K, v: (typeof form)[K]) => setForm((f) => ({ ...f, [k]: v }));

  const imagesRef = useRef(images);
  imagesRef.current = images;
  useEffect(() => () => imagesRef.current.forEach((img) => URL.revokeObjectURL(img.url)), []);

  const addFiles = async (files: FileList | null) => {
    if (!files?.length) return;
    setProcessing(true);
    try {
      const room = MAX_IMAGES - images.length;
      const picked = [...files].filter((f) => f.type.startsWith('image/')).slice(0, room);
      const processed = await Promise.all(
        picked.map(async (file) => {
          const blob = await downscaleImage(file).catch(() => file);
          return { id: newKey(), blob, url: URL.createObjectURL(blob) };
        }),
      );
      setImages((prev) => [...prev, ...processed].slice(0, MAX_IMAGES));
    } finally {
      setProcessing(false);
      if (fileRef.current) fileRef.current.value = '';
    }
  };
  const removeImage = (id: string) =>
    setImages((prev) => {
      const gone = prev.find((i) => i.id === id);
      if (gone) URL.revokeObjectURL(gone.url);
      return prev.filter((i) => i.id !== id);
    });

  const submit = useMutation({
    mutationFn: () => {
      const budgetMinor = form.budget.trim() ? parseMoney(form.budget, artist.currency) : null;
      return api.submitRequest(
        artist.slug,
        {
          name: form.name.trim(),
          email: form.email.trim(),
          phone: form.phone.trim() || undefined,
          idea: form.idea.trim(),
          placement: form.placement.trim(),
          mark: mark ?? undefined,
          size: form.size.trim(),
          style: form.style.trim() || undefined,
          color: form.color,
          isCoverUp: form.isCoverUp,
          budgetMinor: budgetMinor ?? undefined,
          dateFlexibility: form.dateFlexibility.trim() || undefined,
          preferredDates: form.preferredDates.trim() || undefined,
          language: apiLanguage,
          consent: form.consent,
          idempotencyKey: key.get(),
        },
        images.map((i) => i.blob),
      );
    },
    onSuccess: () => {
      key.reset();
      window.scrollTo({ top: 0, behavior: 'smooth' });
    },
  });

  if (submit.data) {
    return (
      <div className="animate-in flex flex-col items-center gap-4 py-8 text-center">
        <span className="inline-flex h-16 w-16 items-center justify-center rounded-full bg-success/15 text-success">
          <PartyPopper className="h-8 w-8" aria-hidden />
        </span>
        <h2 className="font-display text-2xl font-black">{t.intake.successTitle}</h2>
        <p className="max-w-sm text-sm text-muted">{t.intake.successBody}</p>
        <ButtonLink to={`/c/${submit.data.portalToken}`} size="lg">
          {t.intake.openPortal}
        </ButtonLink>
      </div>
    );
  }

  const onSubmit = (e: FormEvent) => {
    e.preventDefault();
    submit.mutate();
  };
  const err = (field: string) => fieldError(submit.error, field);
  const opt = (label: string) => (
    <>
      {label} <span className="font-normal text-muted">({t.common.optional})</span>
    </>
  );
  const valid = form.name.trim() && form.email.includes('@') && form.idea.trim() && form.placement.trim() && form.size.trim() && form.consent;

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-6" noValidate>
      <p className="text-sm text-muted">{t.intake.subtitle}</p>

      <Card className="flex flex-col gap-4">
        <Textarea
          label={t.intake.idea}
          hint={t.intake.ideaHint}
          required
          value={form.idea}
          onChange={(e) => set('idea', e.target.value)}
          maxLength={4000}
          rows={5}
          error={err('idea')}
        />
        <Input
          label={t.intake.placement}
          hint={t.intake.placementHint}
          required
          value={form.placement}
          onChange={(e) => set('placement', e.target.value)}
          error={err('placement')}
        />
        <div>
          <p className="mb-1 text-sm font-medium">{t.diagram.title}</p>
          <p className="mb-3 text-xs text-muted">{t.diagram.optional}</p>
          <BodyDiagram value={mark} onChange={setMark} view={view} onViewChange={setView} />
          {err('mark') && <p className="mt-1 text-xs font-medium text-danger">{err('mark')}</p>}
        </div>
        <div className="grid gap-4 sm:grid-cols-2">
          <Input label={t.intake.size} hint={t.intake.sizeHint} required value={form.size} onChange={(e) => set('size', e.target.value)} error={err('size')} />
          <Input label={opt(t.intake.style)} hint={t.intake.styleHint} value={form.style} onChange={(e) => set('style', e.target.value)} error={err('style')} />
          <Select label={t.intake.color} value={form.color} onChange={(e) => set('color', e.target.value as ColorPreference)}>
            {(Object.keys(t.enums.color) as ColorPreference[]).map((c) => (
              <option key={c} value={c}>
                {t.enums.color[c]}
              </option>
            ))}
          </Select>
          <Input
            label={opt(`${t.intake.budget} (${artist.currency})`)}
            inputMode="decimal"
            value={form.budget}
            onChange={(e) => set('budget', e.target.value)}
            error={err('budgetMinor') ?? (form.budget && parseMoney(form.budget, artist.currency) === null ? t.errors.fixFields : undefined)}
          />
        </div>
        <Checkbox label={t.intake.coverUp} checked={form.isCoverUp} onChange={(e) => set('isCoverUp', e.target.checked)} />
        <div className="grid gap-4 sm:grid-cols-2">
          <Input label={opt(t.intake.preferredDates)} hint={t.intake.preferredDatesHint} value={form.preferredDates} onChange={(e) => set('preferredDates', e.target.value)} />
          <Input label={opt(t.intake.flexibility)} hint={t.intake.flexibilityHint} value={form.dateFlexibility} onChange={(e) => set('dateFlexibility', e.target.value)} />
        </div>
      </Card>

      <Card className="flex flex-col gap-3">
        <div>
          <p className="text-sm font-medium">{opt(t.intake.references)}</p>
          <p className="text-xs text-muted">{t.intake.referencesHint(MAX_IMAGES)}</p>
        </div>
        <ul className="grid grid-cols-3 gap-2 sm:grid-cols-5">
          {images.map((img) => (
            <li key={img.id} className="relative aspect-square overflow-hidden rounded-xl bg-surface-2">
              <img src={img.url} alt="" className="h-full w-full object-cover" />
              <button
                type="button"
                onClick={() => removeImage(img.id)}
                className="absolute top-1 right-1 inline-flex h-8 w-8 items-center justify-center rounded-full bg-black/60 text-white"
                aria-label={t.intake.removeImage}
              >
                <X className="h-4 w-4" aria-hidden />
              </button>
            </li>
          ))}
          {images.length < MAX_IMAGES && (
            <li>
              <button
                type="button"
                onClick={() => fileRef.current?.click()}
                disabled={processing}
                className="flex aspect-square w-full flex-col items-center justify-center gap-1 rounded-xl border-2 border-dashed border-line text-xs text-muted hover:border-accent hover:text-fg"
              >
                <ImagePlus className="h-6 w-6" aria-hidden />
                {processing ? t.intake.processing : t.intake.addImages}
              </button>
            </li>
          )}
        </ul>
        <input ref={fileRef} type="file" accept="image/*" multiple hidden onChange={(e) => void addFiles(e.target.files)} />
        {err('images') && <p className="text-xs font-medium text-danger">{err('images')}</p>}
      </Card>

      <Card className="flex flex-col gap-4">
        <p className="font-semibold">{t.intake.contact}</p>
        <Input label={t.booking.name} autoComplete="name" required value={form.name} onChange={(e) => set('name', e.target.value)} error={err('name')} />
        <div className="grid gap-4 sm:grid-cols-2">
          <Input
            label={t.booking.email}
            type="email"
            autoComplete="email"
            inputMode="email"
            required
            value={form.email}
            onChange={(e) => set('email', e.target.value)}
            error={err('email')}
          />
          <Input label={opt(t.booking.phone)} type="tel" autoComplete="tel" value={form.phone} onChange={(e) => set('phone', e.target.value)} error={err('phone')} />
        </div>
        <Checkbox label={t.intake.consent} checked={form.consent} onChange={(e) => set('consent', e.target.checked)} error={err('consent')} />
      </Card>

      {submit.error && <Notice tone="danger">{errorMessage(submit.error, t)}</Notice>}
      <Button type="submit" size="lg" loading={submit.isPending} disabled={!valid || processing}>
        {t.intake.submit}
      </Button>
    </form>
  );
}
