import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router';
import { api } from '@/lib/api/api';
import { isApiError } from '@/lib/api/client';
import type { RequestCard, TriageAction } from '@/lib/api/types';
import { newKey } from '@/lib/idempotency';
import { errorMessage } from '@/lib/i18n/errors';
import { useT } from '@/lib/i18n/I18nProvider';
import { showToast } from '@/lib/toast';
import { keys } from '../hooks';

type Triage = Exclude<TriageAction, 'Undo'>;

/** Triage with optimistic-concurrency (`expectedVersion`), an Undo toast and stale-version reloads. */
export function useTriage(opts: { onDone?: (card: RequestCard, action: Triage) => void } = {}) {
  const { t } = useT();
  const qc = useQueryClient();
  const navigate = useNavigate();

  const refresh = (id?: string) => {
    void qc.invalidateQueries({ queryKey: keys.requestsAll });
    if (id) void qc.invalidateQueries({ queryKey: keys.request(id) });
  };
  const patchCard = (card: RequestCard) => {
    qc.setQueriesData<RequestCard[]>({ queryKey: keys.requestsAll }, (list) => list?.map((c) => (c.id === card.id ? card : c)));
  };

  const undo = useMutation({
    mutationFn: (id: string) => api.undo(id),
    onSuccess: (card) => {
      patchCard(card);
      refresh(card.id);
      showToast({ title: t.requests.undone, variant: 'success' });
    },
    onError: (error, id) => {
      showToast({ title: errorMessage(error, t), variant: 'error' });
      refresh(id);
    },
  });

  const triage = useMutation({
    mutationFn: ({ card, action }: { card: RequestCard; action: Triage }) =>
      api.triage(card.id, { action, idempotencyKey: newKey(), expectedVersion: card.version }),
    onSuccess: (res, { card, action }) => {
      patchCard(res.request);
      refresh(card.id);
      opts.onDone?.(res.request, action);
      const titles: Record<Triage, string> = {
        Decline: t.requests.declined,
        Save: t.requests.savedForLater,
        Interested: t.requests.markedInterested,
        SuperLike: t.requests.superLiked,
      };
      const actions = [];
      if (res.undoable) actions.push({ label: t.common.undo, onClick: () => undo.mutate(card.id) });
      if (action === 'SuperLike' && res.request.projectId) {
        const projectId = res.request.projectId;
        actions.push({ label: t.requests.openQuote, onClick: () => navigate(`/app/projects/${projectId}`) });
      }
      showToast({ title: titles[action], description: res.request.clientName, variant: 'success', actions, duration: 8000 });
    },
    onError: (error, { card }) => {
      showToast({ title: isApiError(error, 'stale_version') ? t.errors.stale : errorMessage(error, t), variant: 'error' });
      refresh(card.id);
    },
  });

  return { triage, undo };
}
