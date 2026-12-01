import { Send } from 'lucide-react';
import { useId, useState, type FormEvent } from 'react';
import type { Message, MessageSender } from '@/lib/api/types';
import { formatRelative } from '@/lib/format';
import { useT } from '@/lib/i18n/I18nProvider';
import { cn } from '@/lib/cn';
import { Button, Notice } from './ui/primitives';

/** Chat-style thread; `self` decides which side is "me". */
export function MessageThread({
  messages,
  self,
  onSend,
  sending,
  error,
  placeholder,
  emptyText,
  labels,
}: {
  messages: Message[];
  self: MessageSender;
  onSend: (body: string) => Promise<unknown>;
  sending: boolean;
  error?: string | null;
  placeholder: string;
  emptyText: string;
  labels: { self: string; other: string };
}) {
  const { t, locale } = useT();
  const [body, setBody] = useState('');
  const inputId = useId();
  const submit = async (e: FormEvent) => {
    e.preventDefault();
    if (!body.trim()) return;
    try {
      await onSend(body.trim());
      setBody('');
    } catch {
      // error shown by caller
    }
  };
  return (
    <div className="flex flex-col gap-3">
      {messages.length === 0 ? (
        <p className="text-sm text-muted">{emptyText}</p>
      ) : (
        <ol className="flex flex-col gap-2" aria-live="polite">
          {messages.map((m) => {
            const mine = m.sender === self;
            return (
              <li key={m.id} className={cn('flex flex-col', mine ? 'items-end' : 'items-start')}>
                <div
                  className={cn(
                    'max-w-[85%] rounded-2xl px-3.5 py-2 text-sm whitespace-pre-line',
                    mine ? 'rounded-br-md bg-accent text-accent-fg' : 'rounded-bl-md bg-surface-2 text-fg',
                  )}
                >
                  {m.body}
                </div>
                <span className="mt-0.5 px-1 text-[11px] text-muted">
                  {mine ? labels.self : labels.other} · {formatRelative(m.createdAt, locale)}
                </span>
              </li>
            );
          })}
        </ol>
      )}
      <form onSubmit={submit} className="flex items-end gap-2">
        <label className="sr-only" htmlFor={inputId}>
          {placeholder}
        </label>
        <textarea
          id={inputId}
          value={body}
          onChange={(e) => setBody(e.target.value)}
          placeholder={placeholder}
          rows={1}
          maxLength={4000}
          onKeyDown={(e) => {
            if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) void submit(e);
          }}
          className="min-h-11 flex-1 resize-y rounded-xl border border-line bg-surface px-3.5 py-2.5 text-base focus:border-accent focus:outline-none"
        />
        <Button type="submit" size="icon" loading={sending} disabled={!body.trim()} aria-label={t.common.send}>
          {!sending && <Send className="h-4 w-4" aria-hidden />}
        </Button>
      </form>
      {error && <Notice tone="danger">{error}</Notice>}
    </div>
  );
}
