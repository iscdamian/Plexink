import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ArrowDown, ArrowUp, ImagePlus, Trash2 } from 'lucide-react';
import { useRef, useState } from 'react';
import { Button, EmptyState, Input, Notice, Spinner } from '@/components/ui/primitives';
import { api } from '@/lib/api/api';
import type { PortfolioItem } from '@/lib/api/types';
import { downscaleImage } from '@/lib/image';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';

export function PortfolioSection() {
  const { t } = useT();
  const qc = useQueryClient();
  const items = useQuery({ queryKey: keys.portfolio, queryFn: api.portfolio });
  const fileRef = useRef<HTMLInputElement>(null);
  const [progress, setProgress] = useState<{ done: number; total: number } | null>(null);
  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: keys.portfolio });
    void qc.invalidateQueries({ queryKey: ['public'] });
  };

  const uploadFiles = async (files: File[]) => {
    setProgress({ done: 0, total: files.length });
    try {
      for (const [i, file] of files.entries()) {
        const blob = await downscaleImage(file);
        await api.uploadPortfolio(blob);
        setProgress({ done: i + 1, total: files.length });
      }
    } catch (e) {
      showToast({ title: errorMessage(e, t), variant: 'error' });
    } finally {
      setProgress(null);
      invalidate();
    }
  };

  const update = useMutation({
    mutationFn: (v: { id: string; caption?: string; sortOrder: number }) => api.updatePortfolio(v.id, { caption: v.caption, sortOrder: v.sortOrder }),
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
    onSettled: invalidate,
  });
  const remove = useMutation({
    mutationFn: (id: string) => api.deletePortfolio(id),
    onSuccess: () => showToast({ title: t.common.deleted, variant: 'success' }),
    onError: (e) => showToast({ title: errorMessage(e, t), variant: 'error' }),
    onSettled: invalidate,
  });

  const move = async (list: PortfolioItem[], index: number, dir: -1 | 1) => {
    const next = [...list];
    const [item] = next.splice(index, 1);
    if (!item) return;
    next.splice(index + dir, 0, item);
    qc.setQueryData(keys.portfolio, next.map((p, i) => ({ ...p, sortOrder: i })));
    // Persist only the items whose position changed.
    await Promise.all(next.map((p, i) => (p.sortOrder !== i ? api.updatePortfolio(p.id, { caption: p.caption, sortOrder: i }) : null))).catch((e) =>
      showToast({ title: errorMessage(e, t), variant: 'error' }),
    );
    invalidate();
  };

  if (items.isPending) return <Spinner />;
  if (items.isError) return <Notice tone="danger">{errorMessage(items.error, t)}</Notice>;
  const list = [...items.data].sort((a, b) => a.sortOrder - b.sortOrder);

  return (
    <div className="flex flex-col gap-4">
      <div className="flex justify-end">
        <input
          ref={fileRef}
          type="file"
          accept="image/*"
          multiple
          className="sr-only"
          tabIndex={-1}
          onChange={(e) => {
            const files = [...(e.target.files ?? [])];
            e.target.value = '';
            if (files.length) void uploadFiles(files);
          }}
        />
        <Button loading={progress !== null} onClick={() => fileRef.current?.click()}>
          <ImagePlus className="h-4 w-4" aria-hidden />
          {progress ? `${t.settings.uploading} ${progress.done}/${progress.total}` : t.settings.uploadImages}
        </Button>
      </div>
      {list.length === 0 ? (
        <EmptyState icon={<ImagePlus className="h-8 w-8" />} title={t.settings.noPortfolio} />
      ) : (
        <ul className="grid grid-cols-2 gap-3 sm:grid-cols-3">
          {list.map((p, i) => (
            <li key={p.id} className="overflow-hidden rounded-card border border-line bg-surface">
              <img src={p.url} alt={p.caption ?? ''} loading="lazy" className="aspect-square w-full object-cover" />
              <div className="flex flex-col gap-2 p-2">
                <Input
                  label={t.settings.caption}
                  defaultValue={p.caption ?? ''}
                  maxLength={200}
                  onBlur={(e) => {
                    const caption = e.target.value.trim();
                    if (caption !== (p.caption ?? '')) update.mutate({ id: p.id, caption: caption || undefined, sortOrder: p.sortOrder });
                  }}
                />
                <div className="flex items-center justify-between">
                  <div className="flex">
                    <Button variant="ghost" size="icon" aria-label={t.settings.moveUp} disabled={i === 0} onClick={() => void move(list, i, -1)}>
                      <ArrowUp className="h-4 w-4" aria-hidden />
                    </Button>
                    <Button variant="ghost" size="icon" aria-label={t.settings.moveDown} disabled={i === list.length - 1} onClick={() => void move(list, i, 1)}>
                      <ArrowDown className="h-4 w-4" aria-hidden />
                    </Button>
                  </div>
                  <Button
                    variant="ghost"
                    size="icon"
                    aria-label={t.common.delete}
                    loading={remove.isPending && remove.variables === p.id}
                    onClick={() => remove.mutate(p.id)}
                  >
                    {!(remove.isPending && remove.variables === p.id) && <Trash2 className="h-4 w-4 text-danger" aria-hidden />}
                  </Button>
                </div>
              </div>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
